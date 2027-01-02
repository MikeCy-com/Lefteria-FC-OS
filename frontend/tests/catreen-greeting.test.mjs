import test from 'node:test';
import assert from 'node:assert/strict';
import {runConnection} from '../src/lib/admin/zev-connected-api.ts';
import {AccessChanged} from '../src/lib/admin/assistant-knowledge.ts';
test('Catreen greets the live profile by name without a model or network call',async t=>{
  const previous=Object.getOwnPropertyDescriptor(globalThis,'location');
  Object.defineProperty(globalThis,'location',{value:{origin:'https://fixture.test'},configurable:true});
  t.after(()=>{if(previous)Object.defineProperty(globalThis,'location',previous);else delete globalThis.location;});
  t.mock.method(globalThis,'fetch',async()=>{throw Error('Greeting must not fetch');});
  const signal=new AbortController().signal,user={name:'Μαλίν Petkov',username:'mike'};
  const greek=await runConnection({kind:'hello',el:true},signal,user,()=>true);
  assert.equal(greek.text,'Γεια σου Μαλίν. Είμαι η Catreen. Τι θέλεις να κάνουμε;');
  const english=await runConnection({kind:'hello',el:false},signal,{name:'Alex Smith',username:'alex'},()=>true);
  assert.match(english.text,/Hello Alex\. I’m Catreen/u);
  await assert.rejects(runConnection({kind:'hello',el:true},signal,user,()=>false),AccessChanged);
});
