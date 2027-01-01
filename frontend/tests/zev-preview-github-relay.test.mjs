import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';

const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8').replaceAll('\r\n','\n');

test('GitHub relay is the sole, unprivileged service on its private preview link and outbound network',()=>{
  const compose=read('ops/zev/github/compose.yaml');
  const [project,services,networks]=compose.split(/^(?:services|networks):\n/m);
  assert.equal(project.trim(),'name: lf-zev-github');
  assert.deepEqual(services.match(/^  \S.*$/gm),['  zev-github:']);
  assert.match(services,/^    image: haproxy:\S+@sha256:[0-9a-f]{64}$/m);
  for(const entry of ['user: "65534:65534"','read_only: true','cap_drop: [ALL]',
    'security_opt: [no-new-privileges:true]',"volumes: ['./haproxy.cfg:/usr/local/etc/haproxy/haproxy.cfg:ro']",
    'networks: [preview,outbound]'])assert.ok(services.split('\n').includes('    '+entry),entry);
  assert.doesNotMatch(services,/^\s*(?:ports|expose|network_mode|privileged|cap_add|extra_hosts|command|entrypoint):/m);
  assert.deepEqual(networks.trim().split('\n').map(line=>line.trim()),[
    'preview:','external: true','name: lefteria-os-preview_zev_github',
    'outbound:','name: lf-zev-github_outbound'
  ]);
  const preview=read('deploy/preview/compose.yaml');
  assert.match(preview,/^  zev_github: \{internal: true\}$/m);
  assert.match(preview,/^      Zev__Engineering__GitHubRelay: "\$\{PREVIEW_ZEV_GITHUB_RELAY:-false\}"$/m);
});

test('TCP relay requires GitHub SNI, rejects all other traffic, and has a single fixed TLS upstream',()=>{
  const lines=read('ops/zev/github/haproxy.cfg').split('\n').map(line=>line.trim())
    .filter(line=>line&&!line.startsWith('#'));
  assert.ok(lines.includes('mode tcp'));
  assert.deepEqual(lines.filter(line=>/^(?:frontend|backend|listen|bind|default_backend|server\b|tcp-request)\b/.test(line)),[
    'frontend github_api','bind :8443','tcp-request inspect-delay 3s',
    'tcp-request content accept if { req.ssl_hello_type 1 } { req.ssl_sni -i api.github.com }',
    'tcp-request content reject','default_backend github_api_tls','backend github_api_tls',
    'server github api.github.com:443 resolvers docker resolve-prefer ipv4 init-addr libc,none maxconn 3'
  ]);
  assert.equal(lines.some(line=>/^(?:log|use_backend|server-template|http-request|http-response)\b/.test(line)),false);
});
