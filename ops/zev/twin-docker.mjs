// Trusted host tool only. No Compose environment, user-supplied commands, host
// mounts, published ports, external networks, inherited provider keys or live DB.
import {spawnSync} from 'node:child_process';
import {randomBytes} from 'node:crypto';
import {readFileSync} from 'node:fs';
import {setTimeout as delay} from 'node:timers/promises';
import {assertPreviewImage,previewSchemaDigest} from './preview-host-adapter.mjs';
import {checkedPair} from './twin-report.mjs';
import {scenarioScript} from './twin-scenarios.mjs';

export const POSTGRES='postgres:18.7-alpine3.25@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5';
const database='zev_twin',restored='zev_twin_restored',owner='zev_twin_owner',role='zev_twin_app';
const reference='zev_twin_reference';
const label='cy.lefteria.zev.twin',id=/^[0-9a-f]{64}$/;
const fail=code=>{throw Error(code);};
const secret=()=>randomBytes(32).toString('base64');
const equal=(a,b)=>a.source_sha===b.source_sha&&a.images.api===b.images.api&&a.images.web===b.images.web;
const probeScript=String.raw`
(async()=>{
  for(const [url,code] of [['http://api:8080/api/health/live',200],['http://api:8080/api/health/ready',200],
      ['http://web:3000/',200],['http://api:8080/api/admin/auth/me',401]]){
    const r=await fetch(url,{signal:AbortSignal.timeout(6000),redirect:'manual'});
    if(r.status===code)continue;
    process.exit(1);
  }
  console.log('healthy');
})().catch(()=>process.exit(1));
`;

function run(args,{input,env={},timeout=30000,maxBuffer=2*1024*1024}={}){
  // Make both daemon and binary independent of the caller's Docker context.
  const r=spawnSync('/usr/bin/docker',['--host','unix:///var/run/docker.sock',...args],{
    env:{PATH:'/usr/bin:/bin',HOME:'/nonexistent',LANG:'C',...env},input,timeout,
    stdio:['pipe','pipe','pipe'],encoding:'utf8',maxBuffer});
  if(r.error||r.status!==0)fail('twin_docker_'+args[0]+'_failed');
  return r.stdout.trim();
}
function appGrants(){
  const sql=name=>readFileSync(new URL('../postgres/'+name+'.sql',import.meta.url),'utf8');
  // Stream only the fixed application grants to stdin, never mount the checkout.
  const grants=sql('create-app-role').replace('\\ir identity-app-grants.sql',()=>sql('identity-app-grants'))
    .replace(/\\ir (public-(?:sections-app|changelog|first-team-live-status)-grants)\.sql/g,(_,name)=>sql(name));
  if(/^\\i[r ]/m.test(grants))fail('twin_unexpected_grants_include');
  return grants;
}

// Each synthetic poll belongs to a different organization. Its author is disabled,
// has no credential or grants and exists only to satisfy the poll's foreign key.
function pollFixture(seq){
  return `WITH inserted AS (
    INSERT INTO engagement.polls(id,organization_id,question,audience,allowed_roles,is_active,multi_choice,created_by)
    SELECT gen_random_uuid(),'${seq===1?'lefteria_fc':'lefteria_fc_academy'}','Twin kit '||r.marker,
      'all','{}',true,false,a.id
    FROM twin_control.records r CROSS JOIN identity.admin_accounts a
    WHERE r.seq=${seq} AND a.username='zev-twin-polls' AND NOT a.is_active RETURNING id
  )
  INSERT INTO engagement.poll_options(id,poll_id,label,sort_order)
  SELECT gen_random_uuid(),p.id,v.label,v.sort_order FROM inserted p
  CROSS JOIN (VALUES ('Gold',0),('Black',1)) v(label,sort_order);`;
}

export function assertOwnedContainer(row,{container,nonce,image,network,db,volume}){
  const networks=row?.NetworkSettings?.Networks,bindings=row?.HostConfig?.PortBindings;
  const mounts=row?.Mounts??[],volumes=mounts.filter(v=>v.Type==='volume');
  if(!id.test(container)||row?.Id!==container||row.Image!==image||row.Config?.Labels?.[label]!==nonce||
    row.HostConfig?.Privileged!==false||row.HostConfig.ReadonlyRootfs!==true||
    row.HostConfig.NetworkMode!==network||Object.keys(bindings??{}).length||row.HostConfig.PublishAllPorts||
    Object.keys(networks??{}).some(k=>k!==network)||Object.keys(networks??{}).length>1||
    mounts.some(m=>!['tmpfs','volume'].includes(m.Type))||volumes.length!==(db?1:0)||
    db&&(!id.test(volumes[0].Name)||volumes[0].Destination!=='/var/lib/postgresql'||!volumes[0].RW||
      volume&&volumes[0].Name!==volume))fail('twin_unexpected_container');
  return row;
}

export async function withTwin(pair,exercise,docker=run,{prepareCiSchema=false}={}){
  const {previous,candidate}=checkedPair(structuredClone(pair));
  for(const build of [previous,candidate]){
    Object.freeze(build.images);
    Object.freeze(build);
  }
  const nonce=randomBytes(16).toString('hex'),network='lf-zev-twin-'+nonce,mark=label+'='+nonce;
  const objects=new Map(),password=secret(),appPassword=secret(),signing=secret(),otp=secret();
  const before=randomBytes(16).toString('hex'),after=randomBytes(16).toString('hex');
  let networkId,pg,volume,api,web,observer,active,failed=false,baseline,archive,schema,catalog,firstPolls,bothPolls;
  const inspect=(type,key)=>{
    const rows=JSON.parse(docker([type,'inspect',key]));
    if(rows.length!==1)fail('twin_ambiguous_inspection');
    return rows[0];
  };
  const pgMeta=inspect('image',POSTGRES);
  if(!/^sha256:[0-9a-f]{64}$/.test(pgMeta.Id)||!pgMeta.RepoDigests?.some(x=>x.endsWith('@'+POSTGRES.split('@')[1])))
    fail('twin_unpinned_postgres');
  for(const release of [previous,candidate])for(const image of Object.values(release.images)){
    const row=inspect('image',image);
    assertPreviewImage(row,image,release.source_sha);
    if(Object.keys(row.Config?.Volumes??{}).length)fail('twin_app_declares_volumes');
  }
  function own(container){
    if(!objects.has(container))fail('twin_unknown_object');
    const {image,db}=objects.get(container);
    return assertOwnedContainer(inspect('container',container),{container,nonce,image,network,db,volume});
  }
  function isolated(){
    const n=inspect('network',networkId);
    if(n.Id!==networkId||n.Name!==network||n.Driver!=='bridge'||n.Internal!==true||
      n.Labels?.[label]!==nonce||Object.keys(n.Containers??{}).some(key=>!objects.has(key)))
      fail('twin_isolation_lost');
    for(const key of objects.keys()){
      const row=own(key);
      if(row.State.Running&&(row.NetworkSettings.Networks[network]?.NetworkID!==networkId||
        !Object.hasOwn(n.Containers??{},key)))fail('twin_link_missing');
    }
    return true;
  }
  function launch(name,image,env,command=[]){
    const db=name==='postgres';
    isolated();
    const container=docker(['create','--pull=never','--network',network,'--network-alias',name,'--label',mark,
      '--read-only','--cap-drop=ALL','--security-opt=no-new-privileges:true','--log-driver=none',
      '--pids-limit=192','--memory=768m','--cpus=1','--tmpfs','/tmp:rw,nosuid,nodev,size='+(db?'128m':'48m'),
      ...(db?['--cap-add=CHOWN','--cap-add=DAC_OVERRIDE','--cap-add=FOWNER','--cap-add=SETGID','--cap-add=SETUID',
        '--tmpfs','/var/run/postgresql:rw,nosuid,nodev,size=16m']:[]),
      ...Object.keys(env).flatMap(k=>['--env',k]),image,...command],{env});
    if(!id.test(container)||objects.has(container))fail('twin_container_creation_unknown');
    objects.set(container,{db,image});
    const row=own(container);
    if(db)volume=row.Mounts.find(m=>m.Type==='volume').Name;
    docker(['start',container]);
    return container;
  }
  function remove(container){
    own(container);
    // Only the fresh anonymous volume attached at creation is eligible for removal.
    const {db}=objects.get(container);
    if(db&&!id.test(volume))fail('twin_unverified_volume');
    docker(['rm','--force',...(db?['--volumes']:[]),container]);
    objects.delete(container);
  }
  function sql(statement,name=database){
    if(!own(pg).State.Running)fail('twin_database_offline');
    return docker(['exec','-i',pg,'psql','-X','--no-password','-qAt','-v','ON_ERROR_STOP=1','-v','app_role='+role,
      '-U',owner,'-d',name,'-f','-'],{input:statement+'\n',timeout:120000});
  }
  function schemaDigest(name){
    const dump=docker(['exec',pg,'pg_dump','--no-password','--schema-only','--no-owner','--no-privileges',
      '--lock-wait-timeout=5s','-U',owner,'-d',name],{timeout:45000,maxBuffer:32*1024*1024});
    // The Docker runner strips trailing whitespace. Restore a final LF before
    // using the same PG18 restriction-key normalization as the host monitor.
    return previewSchemaDigest(dump+'\n');
  }
  function manifest(name){
    return sql('SELECT count(*),max("MigrationId"),(SELECT count(*) FROM pg_policies),'+
      '(SELECT count(*) FROM pg_constraint),(SELECT count(*) FROM pg_tables WHERE schemaname NOT IN '+
      "('pg_catalog','information_schema')) FROM public.\"__EFMigrationsHistory\";",name);
  }
  function definitions(name){
    // A restore assigns fresh OIDs and can reorder pg_dump statements. Compare
    // named definitions across databases. Keep the exact dump gate on the live disk.
    const snapshot=sql(`SET search_path=pg_catalog;
      WITH ns AS (SELECT oid,nspname FROM pg_namespace
                   WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'),
      objects AS (SELECT c.*,n.nspname FROM pg_class c JOIN ns n ON n.oid=c.relnamespace),
      definitions AS (
        SELECT jsonb_build_array('schema',nspname) AS item FROM ns
        UNION ALL SELECT jsonb_build_array('relation',nspname,relname,relkind,relpersistence,
          relrowsecurity,relforcerowsecurity,pg_get_userbyid(relowner),
          CASE WHEN relkind IN ('v','m') THEN pg_get_viewdef(oid)
               WHEN relkind IN ('i','I') THEN pg_get_indexdef(oid) END) FROM objects
        UNION ALL SELECT jsonb_build_array('column',c.nspname,c.relname,a.attname,
          row_number() OVER (PARTITION BY c.oid ORDER BY a.attnum),format_type(a.atttypid,a.atttypmod),
          a.attnotnull,a.attidentity,a.attgenerated,pg_get_expr(d.adbin,d.adrelid))
          FROM objects c JOIN pg_attribute a ON c.oid=a.attrelid
          LEFT JOIN pg_attrdef d ON d.adrelid=c.oid AND d.adnum=a.attnum
          WHERE a.attnum>0 AND NOT a.attisdropped AND c.relkind IN ('r','p','v','m','f','c')
        UNION ALL SELECT jsonb_build_array('constraint',c.nspname,c.relname,k.conname,
          pg_get_constraintdef(k.oid)) FROM objects c JOIN pg_constraint k ON k.conrelid=c.oid
        UNION ALL SELECT jsonb_build_array('trigger',c.nspname,c.relname,t.tgenabled,pg_get_triggerdef(t.oid))
          FROM objects c JOIN pg_trigger t ON t.tgrelid=c.oid WHERE NOT t.tgisinternal
        UNION ALL SELECT jsonb_build_array('policy',p.*) FROM pg_policies p JOIN ns n ON p.schemaname=n.nspname
        UNION ALL SELECT jsonb_build_array('routine',n.nspname,pg_get_functiondef(p.oid))
          FROM pg_proc p JOIN ns n ON p.pronamespace=n.oid WHERE p.prokind IN ('f','p')
        UNION ALL SELECT jsonb_build_array('enum',n.nspname,t.typname,e.enumlabel,
          row_number() OVER (PARTITION BY t.oid ORDER BY e.enumsortorder))
          FROM pg_type t JOIN ns n ON t.typnamespace=n.oid JOIN pg_enum e ON t.oid=e.enumtypid
        UNION ALL SELECT jsonb_build_array('sequence',c.nspname,c.relname,s.seqstart,s.seqincrement,
          s.seqmax,s.seqmin,s.seqcache,s.seqcycle) FROM pg_sequence s JOIN objects c ON c.oid=s.seqrelid
      )
      SELECT encode(sha256(convert_to(jsonb_agg(item ORDER BY item::text COLLATE "C")::text,'UTF8')),'hex')
        FROM definitions;`,name);
    if(!id.test(snapshot))fail('twin_recovery_catalog_invalid');
    return snapshot;
  }
  function markers(name){return sql("SELECT string_agg(marker,',' ORDER BY seq) FROM twin_control.records;",name);}
  function pollSnapshot(name,count){
    // Verify full poll and option rows, not just row counts or public projections.
    const snapshot=sql(`SELECT encode(sha256(convert_to(jsonb_build_array(
        (SELECT jsonb_agg(p ORDER BY p.id) FROM engagement.polls p),
        (SELECT jsonb_agg(o ORDER BY o.id) FROM engagement.poll_options o)
      )::text,'UTF8')),'hex')
      WHERE (SELECT count(*) FROM engagement.polls)=${count}
        AND (SELECT count(*) FROM engagement.poll_options)=${count*2}
        AND NOT EXISTS (SELECT FROM engagement.poll_votes);`,name);
    if(!id.test(snapshot))fail('twin_poll_snapshot_invalid');
    return snapshot;
  }
  function journeys(stage,expected){
    isolated();
    if(!own(observer).State.Running)fail('twin_observer_unavailable');
    const result=docker(['exec','-i',observer,'node','--input-type=module','-e',scenarioScript],
      {input:JSON.stringify(expected),timeout:25000,maxBuffer:1024});
    isolated();
    if(result!=='verified'){
      const reason=['home','install','club','academy','mobile','admin','slow'].includes(result)?result:'unconfirmed';
      fail('twin_'+stage+'_journey_'+reason);
    }
  }
  function healthy(){
    return docker(['exec',observer,'node','-e',probeScript])==='healthy';
  }
  async function waitFor(check,reason){
    for(let i=0;i<60;i++){
      try{if(check())return;}catch{/* Transient startup. No mutations are retried. */}
      await delay(1000);
    }
    fail(reason);
  }
  function probe(release){
    isolated();
    if(!active||!equal(active,release)||!own(pg).State.Running||!own(web).State.Running||
        own(api).Image!==release.images.api||own(web).Image!==release.images.web)fail('twin_runtime_changed');
    if(failed){
      if(own(api).State.Status!=='exited'||!equal(release,candidate))fail('twin_outage_unconfirmed');
      const liveWeb=docker(['exec',observer,'node','-e',
        "fetch('http://web:3000/app-service-worker.js',{signal:AbortSignal.timeout(6000),redirect:'manual'})"+
        ".then(r=>{if(r.status!==200)process.exit(1);console.log('healthy')}).catch(()=>process.exit(1))"]);
      if(liveWeb!=='healthy')fail('twin_web_outage');
      return false;
    }
    if(!own(api).State.Running||!healthy())fail('twin_health_unconfirmed');
    return true;
  }
  const adapter={
    isolated,probe,
    async switchTo(requested){
      const release=[previous,candidate].find(build=>equal(build,requested));
      if(!release)fail('twin_unexpected_release');
      isolated();
      if(active){remove(web);remove(api);}
      api=launch('api',release.images.api,{
        ASPNETCORE_ENVIRONMENT:'Production',ASPNETCORE_HTTP_PORTS:'8080',Database__Host:'postgres',
        Database__Name:database,Database__Username:role,Database__Password:appPassword,
        MobileAuth__SigningKey:signing,MobileAuth__OtpKey:otp,WebAdmin__Enabled:'false',
        WebPush__Enabled:'false',LegacyMobileBridge__Enabled:'false',SocialMeta__Enabled:'false'});
      web=launch('web',release.images.web,{NODE_ENV:'production',HOST:'0.0.0.0',PORT:'3000',
        ORIGIN:'http://web:3000',INTERNAL_API_ORIGIN:'http://api:8080'});
      active=release;failed=false;
      await waitFor(healthy,'twin_application_not_ready');
      probe(release);
    },
    seedAndBackup(){
      sql("BEGIN; CREATE SCHEMA twin_control; CREATE TABLE twin_control.records(seq integer PRIMARY KEY,marker text NOT NULL);"+
        "INSERT INTO twin_control.records VALUES(1,'"+before+"');"+
        "INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled) "+
        "VALUES(gen_random_uuid(),'zev-twin-polls','Twin fixture','manager',false,false,false);"+pollFixture(1)+"COMMIT;");
      baseline=manifest(database);
      schema=schemaDigest(database);
      // PostgreSQL can move casts from whole arrays to their elements on
      // restore. Round-trip a separate schema-only snapshot first so both
      // catalogs have been parsed once. Never normalize away any expression.
      docker(['exec',pg,'pg_dump','--no-password','-U',owner,'-Fc','--schema-only',
        '-f','/tmp/reference.dump','-d',database],{timeout:120000});
      sql('CREATE DATABASE '+reference+' TEMPLATE template0;');
      docker(['exec',pg,'pg_restore','--exit-on-error','--no-password','-U',owner,'-d',reference,
        '/tmp/reference.dump'],{timeout:120000});
      catalog=definitions(reference);
      firstPolls=pollSnapshot(database,1);
      if(!/^[1-9]\d*\|[^|]+\|\d+\|\d+\|\d+$/.test(baseline)||markers(database)!==before)fail('twin_seed_unconfirmed');
      journeys('baseline',[before]);
      docker(['exec',pg,'pg_dump','--no-password','-U',owner,'-Fc','-f','/tmp/twin.dump',database],{timeout:120000});
      archive=docker(['exec',pg,'sha256sum','/tmp/twin.dump']).split(' ')[0];
      if(!id.test(archive))fail('twin_backup_unconfirmed');
      return archive;
    },
    writeAfterUpgrade(){
      if(pollSnapshot(database,1)!==firstPolls)fail('twin_initial_poll_changed');
      sql("BEGIN; INSERT INTO twin_control.records VALUES(2,'"+after+"');"+pollFixture(2)+"COMMIT;");
      if(markers(database)!==before+','+after)fail('twin_new_write_missing');
      bothPolls=pollSnapshot(database,2);
      journeys('candidate',[before,after]);
    },
    injectFailure(){
      if(!equal(active,candidate)||!probe(candidate))fail('twin_candidate_unconfirmed');
      docker(['stop','--time','10',api]);
      failed=true;
    },
    verifyRecovery(){
      if(!probe(previous))fail('twin_recovery_runtime');
      if(schemaDigest(database)!==schema)fail('twin_recovery_live_schema');
      if(manifest(database)!==baseline)fail('twin_recovery_live_manifest');
      if(markers(database)!==before+','+after)fail('twin_recovery_live_writes');
      if(pollSnapshot(database,2)!==bothPolls)fail('twin_recovery_live_polls');
      if(!archive||docker(['exec',pg,'sha256sum','/tmp/twin.dump']).split(' ')[0]!==archive)fail('twin_archive_changed');
      sql('CREATE DATABASE '+restored+' TEMPLATE template0;');
      docker(['exec',pg,'pg_restore','--exit-on-error','--no-password','-U',owner,'-d',restored,'/tmp/twin.dump'],{timeout:120000});
      if(definitions(restored)!==catalog)fail('twin_recovery_restored_schema');
      if(manifest(restored)!==baseline)fail('twin_recovery_restored_manifest');
      if(markers(restored)!==before)fail('twin_recovery_restored_writes');
      if(pollSnapshot(restored,1)!==firstPolls)fail('twin_recovery_restored_polls');
      if(markers(database)!==before+','+after)fail('twin_recovery_lost_writes');
      journeys('recovery',[before,after]);
      if(pollSnapshot(database,2)!==bothPolls)fail('twin_recovery_lost_polls');
      return probe(previous);
    }
  };
  try{
    networkId=docker(['network','create','--internal','--driver','bridge','--label',mark,network]);
    if(!id.test(networkId))fail('twin_network_creation_unknown');
    pg=launch('postgres',pgMeta.Id,{POSTGRES_DB:database,POSTGRES_USER:owner,POSTGRES_PASSWORD:password,
      POSTGRES_INITDB_ARGS:'--auth-host=scram-sha-256',DATABASE_APP_PASSWORD:appPassword});
    await waitFor(()=>docker(['exec',pg,'pg_isready','-h','127.0.0.1','-U',owner,'-d',database]).includes('accepting connections'),
      'twin_postgres_not_ready');
    // Only the disposable PR job can prepare a newer schema. Both binaries must
    // pass normal readiness against it before and after the app-only rollback.
    // A report for a host release still requires the previous schema unchanged.
    const builds=prepareCiSchema===true?[previous,candidate]:[previous];
    for(const build of builds){
      const migration=launch('migrate',build.images.api,{LEFTERIA_MIGRATION_HOST:'postgres',
        LEFTERIA_MIGRATION_DATABASE:database,LEFTERIA_MIGRATION_USERNAME:owner,LEFTERIA_MIGRATION_PASSWORD:password},['--migrate']);
      if(docker(['wait',migration],{timeout:180000})!=='0')
        fail(build===previous?'twin_previous_schema_failed':'twin_candidate_schema_failed');
      remove(migration);
    }
    sql(appGrants());
    observer=launch('observer',previous.images.web,{},['node','-e','setInterval(()=>{},60000)']);
    return await exercise({previous,candidate,adapter});
  }finally{
    if(id.test(networkId??'')){
      let unresolved=false;
      for(const key of [...objects.keys()].reverse()){
        try{remove(key);}catch{unresolved=true;}
      }
      if(unresolved)fail('twin_cleanup_requires_reconciliation');
      isolated();
      docker(['network','rm',networkId]);
    }
  }
}
