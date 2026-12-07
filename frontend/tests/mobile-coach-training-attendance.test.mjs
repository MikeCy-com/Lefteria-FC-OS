import test from 'node:test';
import assert from 'node:assert/strict';
import { createMobileAuthController } from '../src/lib/mobile/controller.ts';
import { parseCoachTrainingAttendance } from '../src/lib/mobile/coach-training-attendance.ts';

const month = '2026-12';
const id = '11111111-1111-4111-8111-111111111111';
const statsPath = '/api/mobile/coach/attendance/stats';
const valid = {month, organization_id:'lefteria_fc_academy', sessions_with_marks:2, present:3, absent:1};

function setup(reply, role = 'coach') {
  const calls = [];
  const controller = createMobileAuthController({
    baseUrl:'https://club.example', storage:{readToken:()=> 'fixture',write(){},clear(){}},
    async fetch(request) {
      const {pathname} = new URL(request.url);
      if (pathname === statsPath) { calls.push(request); return reply(request); }
      if (pathname.endsWith('/me')) return Response.json({
        id, role, name:'Synthetic', phone:'+35799000000', current_role_available:true, available_roles:[role],
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z'
      });
      if ((pathname.endsWith('/organization') || pathname.endsWith('/management/workspace'))) return Response.json({organization_id:'lefteria_fc_academy',
        organization_name:'Academy',available_organizations:[{id:'lefteria_fc_academy',name:'Academy'}],requires_organization_selection:false});
      if (pathname.endsWith('/logout')) return Response.json({});
      throw new Error('Unexpected route ' + pathname);
    }
  });
  return {controller,calls};
}

test('attendance percentages distinguish no recorded marks from recorded absences', () => {
  assert.deepEqual(parseCoachTrainingAttendance(valid,month), {sessions:2,present:3,absent:1,percentage:75});
  assert.deepEqual(parseCoachTrainingAttendance({...valid,sessions_with_marks:0,present:0,absent:0},month),
    {sessions:0,present:0,absent:0,percentage:null});
  assert.equal(parseCoachTrainingAttendance({...valid,present:0,absent:2},month).percentage,0);
  assert.equal(parseCoachTrainingAttendance({...valid,present:2,absent:1},month).percentage,67);
});

test('rejected payloads cannot supply rates for a different organization, date or denominator', () => {
  for (const patch of [{month:'2026-11'}, {organization_id:'lefteria_fc'}, {present:-1}, {absent:1.2}, {present:'3'},
    {present:Number.MAX_SAFE_INTEGER}, {sessions_with_marks:0}, {sessions_with_marks:7}, {player_name:'Private'}]) {
    assert.equal(parseCoachTrainingAttendance({...valid,...patch},month),null);
  }
});

test('coach report starts one private month-only GET when requested and refuses invalid scopes', async () => {
  const {controller,calls} = setup(() => Response.json(valid));
  assert.equal(controller.coachTrainingAttendanceSession(id,month),null);
  await controller.bootstrap();
  assert.equal(controller.coachTrainingAttendanceSession('another-coach',month),null);
  assert.equal(controller.coachTrainingAttendanceSession(id,'not-a-month'),null);
  const session = controller.coachTrainingAttendanceSession(id,month);
  assert.ok(session && session.isCurrent());
  assert.equal(calls.length,0);
  assert.equal((await session.read(new AbortController().signal)).percentage,75);
  assert.equal(calls.length,1);
  const [request] = calls;
  assert.equal(request.method,'GET');
  assert.equal(new URL(request.url).search,'?month=2026-12');
  assert.equal(request.cache,'no-store');
  assert.equal(request.headers.get('authorization'),'Bearer fixture');
  const parent = setup(() => Response.json(valid),'parent');
  await parent.controller.bootstrap();
  assert.equal(parent.controller.coachTrainingAttendanceSession(id,month),null);
  assert.equal(parent.calls.length,0);
});

test('late coach responses are discarded after logout, including role-denial responses', async () => {
  for (const response of [Response.json(valid),Response.json({code:'account_unavailable'}, {status:403})]) {
    let resolve;
    const held = new Promise(done => {resolve=done;});
    const {controller} = setup(() => held);
    await controller.bootstrap();
    const session = controller.coachTrainingAttendanceSession(id,month);
    const result = session.read(new AbortController().signal);
    await controller.logout();
    resolve(response);
    await assert.rejects(result);
    assert.equal(session.isCurrent(),false);
    assert.equal(controller.getState().status,'anonymous');
  }
});

test('unassigned coaches receive an unavailable panel, errors and revocations remain distinct', async () => {
  for (const [status,code,expected] of [[403,'role_unavailable','denied'],[503,'unavailable','error'],
    [200,'malformed','error'],[403,'account_unavailable','revoked'],[401,'unauthorized','anonymous']]) {
    const {controller} = setup(() => Response.json({code}, {status}));
    await controller.bootstrap();
    const session = controller.coachTrainingAttendanceSession(id,month);
    const result = session.read(new AbortController().signal);
    if (expected === 'denied') assert.equal(await result,null);
    else await assert.rejects(result);
    if (expected === 'revoked') assert.equal(controller.getState().user.current_role_available,false);
    else if (expected === 'anonymous') assert.equal(controller.getState().status,'anonymous');
    else assert.ok(session.isCurrent());
  }
});
