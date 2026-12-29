import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

async function withSignInViews(check) {
  const hooks = registerHooks({
    load(url, context, nextLoad) {
      if (url.endsWith('.svelte')) {
        const filename = fileURLToPath(url);
        const { js } = compile(readFileSync(filename, 'utf8'), { filename, generate: 'server' });
        return { format: 'module', source: js.code, shortCircuit: true };
      }
      if (url.endsWith('.css')) {
        return { format: 'module', source: 'export {};', shortCircuit: true };
      }
      return nextLoad(url, context);
    }
  });
  try {
    const { default: MobileLogin } = await import('../src/lib/mobile/components/MobileLogin.svelte');
    const { default: AdminSignIn } = await import('../src/lib/admin/AdminSignIn.svelte');
    const { default: FootVersLauncher } = await import('../src/lib/mobile/components/FootVersLauncher.svelte');
    const { default: Install } = await import('../src/routes/app/footvers/install/+page@.svelte');
    await check({ MobileLogin, AdminSignIn, FootVersLauncher, Install });
  } finally {
    hooks.deregister();
  }
}

const noop = () => {};
const actions = { onRequestOtp: noop, onVerifyOtp: noop, onChooseRole: noop, onRegisterFan: noop, onStepChange: noop };

test('rendered OTP pattern accepts exactly six ASCII digits', () =>
  withSignInViews(({ MobileLogin }) => {
    const { body } = render(MobileLogin, { props: {
      step: 'otp', phone: '+35799000000', ...actions
    } });
    const otpInput = body.match(/<input\b[^>]*\bdata-testid="otp-input"[^>]*>/)?.[0];
    assert.ok(otpInput, 'The actual OTP input must be rendered.');
    const pattern = otpInput.match(/\bpattern="([^"]*)"/)?.[1];
    assert.ok(pattern, 'The rendered OTP input must declare a validation pattern.');
    const browserPattern = new RegExp(`^(?:${pattern})$`, 'v');
    for (const value of ['000000', '123456', '999999']) {
      assert.equal(browserPattern.test(value), true, `Six ASCII digits must be accepted: ${value}`);
    }
    for (const value of ['', '12345', '1234567', 'abcdef', '12345a', '١٢٣٤٥٦', '１２３４５６']) {
      assert.equal(browserPattern.test(value), false, `Invalid OTP must be rejected: ${value}`);
    }
  }));

test('each member access step has one visible task heading and keeps guest access', () =>
  withSignInViews(({ MobileLogin }) => {
    for (const [step, title, screen] of [
      ['phone', 'Σύνδεση με κινητό', 'phone-step'],
      ['fan_register', 'Εγγραφή φιλάθλου', 'fan-register-step'],
      ['otp', 'Επιβεβαίωση κινητού', 'otp-step'],
      ['choose_role', 'Επίλεξε ρόλο', 'choose-role-step']
    ]) {
      const { body } = render(MobileLogin, { props: {
        ...actions, step, footVers: step === 'fan_register', identities: [{ role: 'fan', name: 'Δοκιμή' }], returnTab: 'matches'
      } });
      assert.equal(body.match(/<h1\b/g)?.length, 1, step);
      assert.ok(body.match(/<h1\b[^>]*>[\s\S]*?<\/h1>/)?.[0].includes(title), step);
      assert.ok(body.includes('data-testid="' + screen + '"'));
      assert.match(body, /data-testid="continue-as-guest"/);
      if (step === 'phone' || step === 'otp') {
        const prompt = step === 'phone' ? 'Χρειάζεσαι βοήθεια;' : 'Δεν έλαβες κωδικό;';
        const trigger = body.match(/<button\b[^>]*aria-label="Βοήθεια: [^>]+>/)?.[0];
        assert.ok(trigger?.includes(prompt), 'Access help matches the active sign-in step');
        assert.match(trigger, /aria-expanded="false"/);
        const panelId = trigger.match(/aria-controls="([^"]+)"/)?.[1];
        assert.ok(panelId && body.includes('id="' + panelId + '"'));
        assert.match(body, /popover="manual"[\s\S]*?Επικοινωνία με τον σύλλογο/);
      }
      if (step === 'fan_register') {
        for (const token of ['given-name','family-name','tel','bday']) assert.ok(body.includes('autocomplete="' + token + '"'));
        assert.match(body, /data-testid="fan-back-btn"/);
      }
      if (step === 'otp') {
        assert.match(body, /autocomplete="one-time-code"/);
        assert.match(body, /<button[^>]*disabled[^>]*data-testid="verify-otp-btn"/);
      }
      if (step === 'choose_role') {
        assert.match(body, /data-testid="choose-role-fan"/);
        assert.doesNotMatch(body, /data-testid="choose-role-(management|coach|parent|player)"/);
      }
    }
  }));

test('short session remains the default and longer sessions are optional', () =>
  withSignInViews(({ MobileLogin, AdminSignIn }) => {
    const phone = render(MobileLogin, { props: actions }).body;
    assert.match(phone, /Σύνδεση για 24 ώρες/);
    assert.doesNotMatch(phone, /data-testid="remember-days"/);
    const remembered = render(MobileLogin, { props: { ...actions, rememberDays: 60 } }).body;
    assert.match(remembered, /data-testid="remember-days"/);
    assert.match(remembered, /Σύνδεση για 60 ημέρες/);
    const staff = render(AdminSignIn, { props: { onLogin: noop, error: 'Δοκιμή' } }).body;
    assert.match(staff, /data-testid="admin-login-error"/);
    assert.match(staff, /autocomplete="current-password"/);
    assert.match(staff, /aria-controls="admin-password"/);
    assert.match(staff, /24 ώρες/);
    assert.doesNotMatch(staff, /data-testid="admin-owner-setup"/);
  }));

test('the club sign-in offers the native handoff and keeps athlete intake separate', () => {
  const source = file => readFileSync(new URL('../src/' + file, import.meta.url), 'utf8');
  for (const path of ['routes/login/+page.svelte', 'lib/public/PublicFooter.svelte']) {
    const view = source(path);
    assert.match(view, /href="\/app\/login\?mode=register"/);
    assert.match(view, /\/academy\/registration/);
  }
  const login = source('routes/app/login/+page.svelte');
  assert.ok(login.includes("$controller.status === 'anonymous' && !$controller.busy"));
  assert.match(login, /page.url.searchParams.get\('mode'\) === 'register'/);
  assert.ok(login.includes("goto('/app?mode=register', { replace: true })"));
  assert.doesNotMatch(login, /controller\.changeStep\('fan_register'\)|controller\.registerFan\(/);
  assert.match(login, /data\.footVersLaunch && \$controller\.step\s*===\s*'phone' && !page\.url\.search/);
  assert.ok(login.includes('<FootVersLauncher href={data.footVersLaunch.open} compact'));
  assert.match(source('routes/register/+server.ts'), /redirect\(307, '\/academy\/registration'\)/);
});

test('rendered launcher offers one account-free open link and an explicit store choice', () =>
  withSignInViews(({ MobileLogin, FootVersLauncher }) => {
    const signIn = render(MobileLogin, { props: { ...actions, step: 'phone' } }).body;
    assert.doesNotMatch(signIn, /fan-register-link|fan-register-step/);
    const href = 'https://native.example.org/app/footvers/open';
    for (const compact of [false, true]) {
      const { body } = render(FootVersLauncher, { props: { href, compact } });
      assert.deepEqual([...body.matchAll(/href="([^"]+)"/g)].map(match=>match[1]),
        [href, '/app/footvers/install']);
      assert.match(body, /rel="noreferrer"/);
      assert.match(body, /Άνοιγμα FootVers/);
      assert.doesNotMatch(body, /callback|authorize|target="_blank"|[?&](?:code|state|phone)=/);
    }
  }));

test('launcher and installer show only available products, with a manual path before hydration', () =>
  withSignInViews(async ({ Install, FootVersLauncher }) => {
    const { installation } = await import('../src/lib/server/footvers-install.ts');
    const club='https://club.example.org', app='https://native.example.org';
    for (const [applePublished,playPublished] of [[false,false],[false,true],[true,false],[true,true]]) {
      const data=installation(club,{club, app, applePublished, playPublished, appleId:'1234567890'});
      const { body }=render(Install,{props:{data}});
      const launcher=render(FootVersLauncher,{props:{href:app+'/app/footvers/open',
        ios:data.ios, android:data.android}}).body;
      assert.equal(body.includes('https://apps.apple.com/app/id1234567890'),applePublished);
      assert.equal(body.includes('https://play.google.com/store/apps/details?id=cy.lefteria.footvers'),playPublished);
      assert.ok(body.includes('href="/app"'));
      assert.equal(body.includes('data:image/gif;base64,'),applePublished || playPublished);
      assert.equal(body.includes('id="app-link"'),applePublished || playPublished);
      assert.equal(body.includes(app + '/app/footvers/open'),applePublished || playPublished);
      assert.equal(launcher.includes('Εγκατάσταση στο κινητό'),applePublished || playPublished);
      assert.equal(launcher.includes('Μόνο αν το έχεις ήδη εγκαταστήσει'),!applePublished && !playPublished);
      assert.doesNotMatch(body,/\/callback|authorize|target="_blank"|[?&](?:code|state|phone)=/);
    }
  }));
