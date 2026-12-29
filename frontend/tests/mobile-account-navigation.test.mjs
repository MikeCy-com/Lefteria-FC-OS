import {test} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';

const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('member access surfaces compile without accessibility or stale binding warnings',()=>{
  for(const filename of ['lib/mobile/components/MobileLogin.svelte','lib/mobile/components/MobileGuestHome.svelte','routes/app/login/+page.svelte']){
    const source=read(filename);
    const {warnings}=compile(source,{filename,generate:'client'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')||w.code==='non_reactive_update'||w.code==='css_unused_selector'),[],filename);
    assert.doesNotMatch(source,/sessionStorage|localStorage|fetch\(|\{@html/);
  }
});

test('real member sign-in markup preserves short sessions, code verification and role-specific destinations',async t=>{
  const hooks=registerHooks({
    load(url,context,nextLoad){
      if(url.endsWith('.svelte')){
        const filename=fileURLToPath(url);
        const {js}=compile(readFileSync(filename,'utf8'),{filename,generate:'server'});
        return {format:'module',source:js.code,shortCircuit:true};
      }
      if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
      return nextLoad(url,context);
    }
  });
  t.after(()=>hooks.deregister());
  const {default:Login}=await import('../src/lib/mobile/components/MobileLogin.svelte');
  const noop=()=>{};
  const page=(props={})=>render(Login,{props:{
    phone:'+35799000000',onRequestOtp:noop,onVerifyOtp:noop,onChooseRole:noop,
    onRegisterFan:noop,onStepChange:noop,...props
  }}).body;

  const phone=page();
  assert.match(phone,/Σύνδεση για 24 ώρες/);
  assert.match(phone,/class="remember-duration[^"]*"[^>]*hidden/);
  assert.match(phone,/href="\/app\?tab=contact"/);
  assert.doesNotMatch(phone,/href="[^"]*99000000/);
  assert.doesNotMatch(phone,/fan-register-link|fan-register-step/);
  assert.doesNotMatch(page({step:'fan_register'}),/fan-register-step|<input [^>]+required/);
  const registration=page({step:'fan_register',footVers:true});
  assert.equal(registration.match(/<input [^>]+required/g)?.length,4);
  assert.doesNotMatch(registration,/request-otp-btn/);
  const otp=page({step:'otp',rememberDays:60,resendSeconds:10});
  assert.match(otp,/Σύνδεση για 60 ημέρες/);
  assert.match(otp,/autocomplete="one-time-code"/);
  assert.match(otp,/<button[^>]+disabled[^>]+data-testid="verify-otp-btn"/);
  assert.match(otp,/role="timer"[^>]*>Επανάληψη σε 10 δευτ\./);
  assert.doesNotMatch(otp,/data-testid="resend-otp"/);
  assert.match(page({step:'otp',resendSeconds:82}),/Επανάληψη σε 82 δευτ\./);
  assert.doesNotMatch(page({step:'otp',resendSeconds:1}),/data-testid="resend-otp"/);
  assert.match(page({step:'otp',resendSeconds:0}),/data-testid="resend-otp"/);

  const roles=page({step:'choose_role',returnTab:'gamehub',identities:[
    {role:'parent',name:'Κηδεμόνας'}, {role:'fan',name:'Φίλαθλος'}
  ]});
  assert.match(roles,/role-intent-parent"[^>]*>Μετάβαση στην αρχική του ρόλου/);
  assert.match(roles,/role-intent-fan"[^>]*>Πρόσβαση στη ζητούμενη σελίδα/);
  assert.equal(roles.match(/data-testid="choose-role-(parent|fan)"/g)?.length,2);
  assert.doesNotMatch(roles,/choose-role-management|choose-role-player|choose-role-coach/);
});
