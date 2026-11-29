import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=p=>readFileSync(new URL('../../ops/postgres/'+p,import.meta.url),'utf8');
test('reviewed finance and poll admin grants have exact signatures in the global security allowlist',()=>{
 const check=read('web-admin-auth-permissions-check.sql');
 for(const [file,schema,count] of [['payabl-finance-grants.sql','finance',13],['engagement-polls-grants.sql','engagement',5]]){
   const blocks=[...read(file).matchAll(/GRANT EXECUTE ON FUNCTION\s+([^;]+?)\s+TO\s+:"admin_auth_role"\s*;/gi)];
   const names=blocks.flatMap(m=>[...m[1].matchAll(new RegExp(schema+'\\.\\w+\\s*\\([^()]*\\)','g'))].map(m=>m[0].replace(/\s+/g,'')));
   assert.equal(new Set(names).size,count,file);
   for(const name of names)assert.ok(check.includes("'"+name+"'"+(schema==='finance'?'::regprocedure':'')),name);
 }
 assert.match(check,/Admin-auth role can execute an unexpected security-definer routine/);
});
