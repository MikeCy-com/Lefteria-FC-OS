import assert from 'node:assert/strict';

/** Use the visible disclosure exactly as a user would; never force a hidden action. */
export async function revealRecordAction(action) {
  await action.waitFor({state:'attached'});
  if(!await action.isVisible()){
    const group=action.locator('xpath=ancestor::*[@data-record-actions][1]');
    assert.equal(await group.count(),1,'A hidden record action must belong to its own disclosure');
    await group.locator('[data-record-actions-trigger]').click();
    await action.waitFor({state:'visible'});
  }
  return action;
}

export async function clickRecordAction(action) {
  await revealRecordAction(action);
  await action.click();
}
