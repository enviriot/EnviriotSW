import assert from 'node:assert/strict';
import { test } from 'node:test';
import { resolveStatus } from '../../Output/www/ide/services/value-format.js';

// Варианты в том виде, в каком их отдаёт сервер: у объекта-источника value - строковый ключ, у массива - индекс.
const msStatus = [
  { value: '0', label: 'offline', background: '#b91c1c' },
  { value: '1', label: 'online', background: '#2f7d20' },
  { value: '2', label: 'sleep', background: '#2563eb' },
];
const msArgs = { valueField: 'st', noteField: 'via' };

test('object value picks the variant by valueField and the note by noteField', () => {
  assert.deepEqual(resolveStatus({ st: 1, via: 'gw' }, msStatus, msArgs),
    { known: true, label: 'online', title: '', background: '#2f7d20', note: 'gw' });
});

test('a plain value is the key itself, even when valueField is set', () => {
  assert.equal(resolveStatus(2, msStatus, msArgs).label, 'sleep');
  assert.equal(resolveStatus(2, msStatus, msArgs).note, '');
});

test('an array source matches by its numeric index', () => {
  const twi = [{ value: 0, label: 'Offline', background: 'Tomato' }, { value: 1, label: 'Online', background: 'MediumAquamarine' }];
  assert.equal(resolveStatus(1, twi).label, 'Online');
});

test('a value outside the source, or no source at all, is unknown', () => {
  for(const [value, options] of [[{ st: -1 }, msStatus], [undefined, msStatus], [{ st: 1 }, null], [{ st: { x: 1 } }, msStatus]]) {
    const status = resolveStatus(value, options, msArgs);
    assert.equal(status.known, false);
    assert.equal(status.label, 'unknown');
    assert.equal(status.background, '');
  }
});
