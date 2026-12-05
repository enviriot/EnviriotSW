// Run: node --experimental-vm-modules --test Tests/WebUI/LplcConstantEditorTests.mjs
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import { createContext, SourceTextModule, SyntheticModule } from 'node:vm';
import { ViewStore } from '../../Output/www/ide/services/view-store.js';
import { DocumentSession } from '../../Output/www/ide/components/document-session.js';
import { CELL, CANVAS_PAD, ICON_SIZE } from '../../Output/www/ide/components/logram-scene.js';

// Keep the real component, scene, viewport and store; replace only Lit/DOM integration.
const template = (strings, ...values) => ({ strings, values });
class LitElement {
  constructor() {
    this.updateComplete = Promise.resolve();
    this.renderRoot = { querySelector: () => null };
  }
  addController() {}
  requestUpdate() {}
  disconnectedCallback() {}
}
const context = createContext({
  console,
  document: { activeElement: { tagName: 'X13-LOGRAM-DOCUMENT' } },
  window: { addEventListener() {}, removeEventListener() {} },
  customElements: { define() {} },
});
const modules = new Map();
function load(url) {
  if(!modules.has(url.href)) {
    modules.set(url.href, (async () => {
      let module;
      if(url.pathname.endsWith('/lib/lit-all.min.js')) {
        module = new SyntheticModule(['LitElement', 'html', 'svg', 'css', 'styleMap'], function() {
          this.setExport('LitElement', LitElement);
          for(const name of ['html', 'svg', 'css']) this.setExport(name, template);
          this.setExport('styleMap', (value) => value);
        }, { context, identifier: url.href });
      }
      else if(['/context-menu.js', '/breadcrumb-bar.js'].some((name) => url.pathname.endsWith(name))) {
        module = new SyntheticModule([], () => {}, { context, identifier: url.href });
      }
      else {
        module = new SourceTextModule(await readFile(url, 'utf8'), { context, identifier: url.href });
      }
      await module.link((specifier, parent) => load(new URL(specifier, parent.identifier)));
      return module;
    })());
  }
  return modules.get(url.href);
}
const module = await load(new URL('../../Output/www/ide/components/logram-document.js', import.meta.url));
await module.evaluate();
const { X13LogramDocument, TEXT_GAP, TEXT_BASELINE, TRACE_RISE } = module.namespace;
const buttonsModule = await load(new URL('../../Output/www/ide/editors/action-buttons.js', import.meta.url));
const { X13ActionButtons } = buttonsModule.namespace;

function* templates(value) {
  if(Array.isArray(value)) {
    for(const item of value) yield* templates(item);
  }
  else if(value?.strings && value?.values) {
    yield value;
    for(const item of value.values) yield* templates(item);
  }
}
function find(doc, marker) {
  return [...templates(doc.render())].find((node) => node.strings.join('').includes(marker));
}
function binding(node, suffix) {
  assert.ok(node, `Missing template for ${suffix}`);
  const index = node.strings.findIndex((part) => part.endsWith(suffix));
  assert.notEqual(index, -1, `Missing binding ${suffix}`);
  return node.values[index];
}
function event(currentTarget, key) {
  return {
    currentTarget, key, prevented: false, stopped: false,
    preventDefault() { this.prevented = true; },
    stopPropagation() { this.stopped = true; },
  };
}
function fixture(displayValue = '') {
  const doc = new X13LogramDocument();
  const commits = [], rpcs = [];
  const block = { vid: 'lplc#/dev/node/pa1/F1', editor: 'LogramBlock', x: 2, y: 3, width: 5, height: 2 };
  const pin = { vid: block.vid + '/in.B', editor: 'LogramPin', name: 'B', pinDirection: 'in', pinIndex: 1, constantEditable: true, displayValue };
  doc.view = 'lplc';
  doc.api = { commit: async (vid, value) => commits.push([vid, value]), rpc: async (...args) => rpcs.push(args) };
  doc.rows = [block, pin];
  doc.willUpdate(new Map([['rows', []]]));
  return { doc, block, pin, commits, rpcs };
}
function packetFixture(displayValue = '') {
  const f = fixture(displayValue);
  const session = new DocumentSession(() => f.doc.api);
  const document = session.graphDocument('lplc', '/dev/node/pa1', true);
  f.block.level = 1;
  f.pin.level = 2;
  f.doc.store = document.store;
  f.doc.updated(new Map([['store', null]]));
  const send = (packet) => {
    const previous = f.doc.rows;
    session.route(JSON.parse(JSON.stringify(packet)), document);
    f.doc.willUpdate(new Map([['rows', previous]]));
  };
  send({ type: 'evnt.add', vid: 'lplc#/dev/node/pa1', editor: 'LogramCanvas', level: 0 });
  return { ...f, send };
}
function edit(f) {
  const label = find(f.doc, 'class="pin-constant"');
  const click = event({ getBoundingClientRect: () => ({ right: 180, top: 60, width: 20, height: 20 }) });
  binding(label, '@dblclick=')(click);
  assert.equal(click.stopped, true);
  assert.equal(click.prevented, true);
  const input = {
    value: f.doc.constantState.value,
    validationMessage: '', focused: false, selected: false,
    setCustomValidity(value) { this.validationMessage = value; },
    reportValidity() { this.reported = true; },
    focus() { this.focused = true; },
    select() { this.selected = true; },
  };
  f.doc.renderRoot.querySelector = () => input;
  f.doc.updated(new Map([['constantState', null]]));
  const field = find(f.doc, 'class="constant-input"');
  return {
    input,
    key: (key) => binding(field, '@keydown=').call(f.doc, event(input, key)),
    blur: () => binding(field, '@blur=').call(f.doc, event(input)),
  };
}

for(const cmd of ['add-twi:0', 'add-twi:1', 'add-serial:1', 'add-serial:2', 'add-block:LPLC/Math/ADD', 'add-pin:OUT:4', 'add-var:Int32']) {
  test(`LPLC menu sends ${cmd} with the captured canvas position`, () => {
    const f = fixture();
    const vid = 'lplc#/dev/node/Logic';
    const item = { cmd, enabled: true, willful: false };
    f.doc.menuState = { vid, items: [item], x: 120, y: 80, top: 7, left: 12 };
    binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd, willful: false, item } });
    assert.equal(f.rpcs.length, 1);
    assert.equal(f.rpcs[0][0], vid);
    assert.equal(f.rpcs[0][1], cmd);
    assert.equal(f.rpcs[0][2].top, 7);
    assert.equal(f.rpcs[0][2].left, 12);
    assert.equal(f.doc.menuState, null);
    assert.equal(f.doc.nameState, null);
  });
}

for(const value of ['SDA', 22, 0, false]) {
  test(`LPLC block menu forwards typed constructor value ${value}`, () => {
    const f = fixture();
    const vid = 'lplc#/dev/node/Logic/TWI0';
    const cmd = 'set-arg';
    const item = { cmd, enabled: true, willful: false, args: { name: 'Pin', value } };
    f.doc.menuState = { vid, items: [item], x: 120, y: 80 };
    binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd, willful: false, item } });
    assert.deepEqual(f.rpcs, [[vid, cmd, item.args]]);
    assert.equal(f.doc.menuState, null);
    assert.equal(f.doc.nameState, null);
  });
}

for(const cmd of ['add-twi:0', 'add-serial:1', 'add-serial:2', 'set-arg']) {
  test(`server Logram does not dispatch the LPLC-only command ${cmd}`, () => {
    const f = fixture();
    f.doc.view = 'logram';
    const item = { cmd, enabled: true, willful: false };
    f.doc.menuState = { vid: 'logram#/diagram', items: [item], x: 120, y: 80, top: 7, left: 12 };
    binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd, willful: false, item } });
    assert.deepEqual(f.rpcs, []);
  });
}

test('constructor row menu uses its virtual target and scalar editor sends a typed value', async () => {
  const f = packetFixture();
  f.send({ type: 'evnt.add', ...f.block, height: 2, constructorRows: [{ name: 'Seed', label: 'Seed', position: 1, value: 7, text: '7.00', format: '{0:F2}', editable: true }] });
  const menus = [];
  f.doc.api.menu = async vid => { menus.push(vid); return { items: [] }; };
  const row = find(f.doc, 'class="constructor-value"');
  const e = { ...event({}), clientX: 120, clientY: 80 };
  await binding(row, '@contextmenu=')(e);
  const vid = f.block.vid + '/args.Seed';
  assert.deepEqual(menus, [vid]);
  const item = { cmd: 'edit-arg', args: { name: 'Seed', value: 7 } };
  binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: 'edit-arg', item } });
  assert.equal(f.doc.argumentState.text, '7');
  const input = { value: '12.5', setCustomValidity() {}, reportValidity() {} };
  const field = find(f.doc, 'class="argument-input name-input"');
  binding(field, '@input=').call(f.doc, event(input));
  assert.equal(f.doc.argumentState.preview, '12.50');
  await binding(field, '@keydown=').call(f.doc, event(input, 'Enter'));
  assert.equal(f.rpcs[0][0], vid);
  assert.equal(f.rpcs[0][1], 'set-arg');
  assert.equal(f.rpcs[0][2].value, 12.5);
  assert.equal(f.doc.argumentState, null);
});

function constructorPointerFixture(t, argument = {}) {
  const f = packetFixture();
  const constructorRows = [{ name: 'Seed', label: 'Seed', position: 1, value: 7, text: '7', editable: true, ...argument }];
  f.send({ type: 'evnt.add', ...f.block, height: 3, constructorRows });
  f.send({ type: 'evnt.add', ...f.pin, pinIndex: 2 });
  const listeners = new Map();
  t.mock.method(context.window, 'addEventListener', (name, callback) => listeners.set(name, callback));
  t.mock.method(context.window, 'removeEventListener', (name, callback) => {
    if(listeners.get(name) === callback) listeners.delete(name);
  });
  const surface = { getBoundingClientRect: () => ({ left: 100, top: 50 }) };
  f.doc.renderRoot.querySelector = selector => selector === '.surface' ? surface : null;
  const scale = 1;
  const row = find(f.doc, 'class="constructor-value"');
  const down = ({ fraction = 0.5, button = 0, ctrlKey = false } = {}) => {
    const e = { ...event({}), button, ctrlKey,
      clientX: 100 + ((f.block.x + f.block.width * fraction) * CELL + CANVAS_PAD) * scale,
      clientY: 50 + ((f.block.y + 1) * CELL + CANVAS_PAD) * scale };
    const index = row.strings.findIndex(part => part.endsWith('@pointerdown='));
    if(index >= 0) row.values[index].call(f.doc, e);
    if(!e.stopped) binding(find(f.doc, 'class="viewport"'), '@pointerdown=').call(f.doc, e);
    return e;
  };
  return { ...f, row, listeners, scale, down };
}

for(const [state, argument] of [['editable', {}], ['readonly', { editable: false }], ['invalid', { error: 'Value is unavailable' }]]) {
  for(const [area, fraction] of [['label', 0.2], ['middle', 0.5], ['value', 0.8]]) {
    test(`constructor ${state} ${area} area starts a block drag and commits position only`, t => {
      const f = constructorPointerFixture(t, argument);
      const down = f.down({ fraction });
      assert.equal(down.stopped, false);
      assert.equal(down.prevented, true);
      assert.equal(f.doc.selected.type, 'element');
      assert.deepEqual([...f.doc.dragState.vids], [f.block.vid]);
      assert.equal(f.doc.wireDraft, null);
      f.listeners.get('pointermove')({ clientX: down.clientX + 1.6 * CELL * f.scale, clientY: down.clientY + 2.2 * CELL * f.scale });
      assert.ok(Math.abs(f.doc.dragState.dx - 1.6) < 1e-10);
      assert.ok(Math.abs(f.doc.dragState.dy - 2.2) < 1e-10);
      assert.equal(f.doc.rows.find(row => row.vid === f.block.vid).x, f.block.x);
      assert.deepEqual(f.commits, []);
      f.listeners.get('pointerup')();
      assert.equal(f.doc.dragState, null);
      assert.equal(f.listeners.size, 0);
      assert.equal(f.commits.length, 1);
      assert.equal(f.commits[0][0], f.block.vid);
      assert.deepEqual(JSON.parse(JSON.stringify(f.commits[0][1])), { top: f.block.y + 2, left: f.block.x + 2 });
      assert.deepEqual(f.rpcs, []);
      assert.equal(f.doc.argumentState, null);
    });
  }
}

test('constructor row ctrl-click toggles block selection without dragging or editing', t => {
  const f = constructorPointerFixture(t);
  f.down({ ctrlKey: true });
  assert.equal(f.doc.selected?.type, 'element');
  assert.deepEqual([...f.doc.selected.vids], [f.block.vid]);
  assert.equal(f.doc.dragState, null);
  assert.equal(f.listeners.size, 0);
  f.down({ ctrlKey: true });
  assert.equal(f.doc.selected, null);
  assert.deepEqual(f.commits, []);
  assert.deepEqual(f.rpcs, []);
});

test('constructor row right-click opens the argument menu without starting a drag', async t => {
  const f = constructorPointerFixture(t);
  const menus = [];
  f.doc.api.menu = async vid => { menus.push(vid); return { items: [] }; };
  const down = f.down({ button: 2 });
  assert.equal(f.doc.dragState, null);
  assert.equal(f.doc.selected, null);
  assert.equal(f.listeners.size, 0);
  const e = { ...event({}), clientX: down.clientX, clientY: down.clientY };
  await binding(f.row, '@contextmenu=').call(f.doc, e);
  assert.equal(e.prevented, true);
  assert.equal(e.stopped, true);
  assert.deepEqual(menus, [f.block.vid + '/args.Seed']);
  assert.equal(f.doc.menuState.vid, f.block.vid + '/args.Seed');
  assert.deepEqual(f.commits, []);
  assert.deepEqual(f.rpcs, []);
});

function logramParameterFixture() {
  const f = fixture();
  f.doc.view = 'logram';
  const block = { vid: 'logram#/L1/A01', editor: 'LogramBlock', name: 'A01', x: 3, y: 2, width: 6, height: 5, constructorRows: [
    { name: 'OnDelay', label: 'OnDelay', position: 1, text: '1500', value: '1500', format: null, editable: true },
    { name: 'OffDelay', label: 'OffDelay', position: 2, text: '0', value: '0', format: null, editable: false }] };
  const pin = { vid: block.vid + '/In', editor: 'LogramPin', name: 'In', pinDirection: 'in', pinIndex: 3 };
  f.doc.rows = [block, pin];
  f.doc.willUpdate(new Map([['rows', []]]));
  return { ...f, block };
}

test('Logram parameter row targets its child topic and sends the entered text to the server', async () => {
  const f = logramParameterFixture();
  const menus = [];
  f.doc.api.menu = async vid => { menus.push(vid); return { items: [] }; };
  await binding(find(f.doc, 'class="constructor-value"'), '@contextmenu=')({ ...event({}), clientX: 120, clientY: 80 });
  assert.deepEqual(menus, [f.block.vid + '/OnDelay']);
  const item = { cmd: 'edit-param', args: { name: 'OnDelay', text: '1500' } };
  binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: 'edit-param', item } });
  assert.equal(f.doc.argumentState.text, '1500');
  const input = { value: ' 2500 ', setCustomValidity() {}, reportValidity() {} };
  const field = find(f.doc, 'class="argument-input name-input"');
  binding(field, '@input=').call(f.doc, event(input));
  assert.equal(f.doc.argumentState.preview, undefined, 'the server parses parameter text by its kind');
  await binding(field, '@keydown=').call(f.doc, event(input, 'Enter'));
  assert.deepEqual(JSON.parse(JSON.stringify(f.rpcs)), [[f.block.vid + '/OnDelay', 'set-param', { name: 'OnDelay', text: ' 2500 ' }]]);
  assert.equal(f.doc.argumentState, null);
});

test('Logram parameter menu forwards Boolean choices and ignores edits of a readonly row', () => {
  const f = logramParameterFixture();
  const choice = { cmd: 'set-param', args: { name: 'OnDelay', text: 'true' } };
  f.doc.menuState = { vid: f.block.vid + '/OnDelay', items: [choice], x: 120, y: 80 };
  binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: 'set-param', item: choice } });
  assert.deepEqual(f.rpcs, [[f.block.vid + '/OnDelay', 'set-param', choice.args]]);
  const edit = { cmd: 'edit-param', args: { name: 'OffDelay', text: '0' } };
  f.doc.menuState = { vid: f.block.vid + '/OffDelay', items: [edit], x: 120, y: 80 };
  binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: 'edit-param', item: edit } });
  assert.equal(f.doc.argumentState, null);
});

test('double-click on a parameter or constructor row is left to the block, which opens itself', t => {
  context.CustomEvent = class { constructor(type, init) { this.type = type; this.detail = init?.detail; } };
  t.after(() => { delete context.CustomEvent; });
  for(const f of [logramParameterFixture(), constructorPointerFixture(t)]) {
    const dispatched = [];
    f.doc.dispatchEvent = e => dispatched.push(e);
    const row = find(f.doc, 'class="constructor-value"');
    assert.equal(row.strings.some(part => part.endsWith('@dblclick=')), false, `${f.doc.view}: the row has no double-click of its own`);
    binding(find(f.doc, 'class="block-body'), '@dblclick=')();
    assert.deepEqual(dispatched.map(e => [e.type, e.detail.cmd, e.detail.path]), [['segment-command', 'open', f.block.vid.slice(f.block.vid.indexOf('#') + 1)]]);
    assert.equal(f.doc.argumentState, null);
  }
});

test('LPLC constructor row toolbar acts on the block and Delete clears the argument', t => {
  const f = constructorPointerFixture(t);
  context.CustomEvent = class { constructor(type, init) { this.type = type; this.detail = init?.detail; } };
  t.after(() => { delete context.CustomEvent; });
  const dispatched = [];
  f.doc.dispatchEvent = e => dispatched.push([e.detail.cmd, e.detail.path]);
  const vid = f.block.vid + '/args.Seed';
  const command = item => {
    f.doc.menuState = { vid, items: [item], x: 1, y: 1 };
    binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: item.cmd, item } });
  };
  for(const cmd of ['open', 'show-in-workspace', 'copy-path']) command({ cmd });
  assert.deepEqual(dispatched, ['open', 'show-in-workspace', 'copy-path'].map(cmd => [cmd, '/dev/node/pa1/F1']));
  dispatched.length = 0;
  for(const cmd of ['open', 'copy-path']) command({ cmd, args: { path: '/dev/node/pa1/F1/#LPLC.args.Seed' } });
  assert.deepEqual(dispatched, [['open', '/dev/node/pa1/F1'], ['copy-path', '/dev/node/pa1/F1/#LPLC.args.Seed']], 'Copy path takes the field path the server names, Open stays on the block');
  command({ cmd: 'set-arg', args: { name: 'Seed', unset: true } });
  assert.deepEqual(f.rpcs, [[vid, 'set-arg', { name: 'Seed', unset: true }]]);
});

test('an input fed from outside the diagram is drawn as a rectangle, as in ES; other pin dots stay circles', () => {
  const f = fixture();
  const variable = { vid: 'lplc#/dev/node/M2', editor: 'LogramVariable', name: 'M2', x: 10, y: 6, width: 3, height: 1 };
  const shapes = (pinSource, variableSource) => {
    f.doc.rows = [f.block, { ...f.pin, ...pinSource }, { ...variable, ...variableSource }];
    f.doc.willUpdate(new Map([['rows', []]]));
    return [...templates(f.doc.render())]
      .filter(n => /^<(rect|circle) class=$/.test(n.strings[0]) && String(n.values[0]).startsWith('pin-dot'))
      .map(n => n.strings[0].slice(1, n.strings[0].indexOf(' '))).sort();
  };
  const outside = { sourceVid: 'lplc#/Test/L1/LED', sourceLocal: false };
  assert.deepEqual(shapes({}, {}), ['circle', 'circle']);
  assert.deepEqual(shapes({}, outside), ['circle', 'rect'], 'variable bound outside by Logram.bind');
  assert.deepEqual(shapes(outside, outside), ['rect', 'rect'], 'block input whose source is not drawn');
});

test('variable dots open their own menu in both views, and toolbar commands reach the shell with a topic path', async t => {
  let f;
  for(const [view, vid] of [['lplc', 'lplc#/dev/node/M1'], ['logram', 'logram#/L1/v1']]) {
    f = fixture();
    f.doc.view = view;
    f.doc.rows = [{ vid, editor: 'LogramVariable', name: 'v1', x: 4, y: 6, width: 3, height: 1 }];
    f.doc.willUpdate(new Map([['rows', []]]));
    const menus = [];
    f.doc.api.menu = async vid => { menus.push(vid); return { items: [] }; };
    f.doc.renderRoot.querySelector = selector => selector === '.surface' ? { getBoundingClientRect: () => ({ left: 100, top: 50 }) } : null;
    const at = (cellX, cellY) => ({ ...event({}), clientX: 100 + cellX * CELL + CANVAS_PAD, clientY: 50 + cellY * CELL + CANVAS_PAD });
    const contextMenu = binding(find(f.doc, 'class="viewport"'), '@contextmenu=');
    for(const cellX of [4, 7, 5.5]) await contextMenu.call(f.doc, at(cellX, 6));
    assert.deepEqual(menus, [vid + '#in', vid + '#out', vid], view);
  }

  context.CustomEvent = class { constructor(type, init) { this.type = type; this.detail = init?.detail; } };
  t.after(() => { delete context.CustomEvent; });
  const dispatched = [];
  f.doc.dispatchEvent = e => dispatched.push([e.type, e.detail.cmd, e.detail.path]);
  const command = (vid, item) => {
    f.doc.menuState = { vid, items: [item], x: 1, y: 1 };
    binding(find(f.doc, '<x13-context-menu'), '@menu-command=').call(f.doc, { detail: { cmd: item.cmd, item } });
  };
  command('logram#/L1/v1#in', { cmd: 'show-in-workspace', args: { path: '/src/value' } });
  command('logram#/L1/v1#in', { cmd: 'copy-path' });
  command('logram#/L1/v1#out', { cmd: 'open' });
  command('logram#/L1/v1#out', { cmd: 'show-in-workspace' });
  assert.deepEqual(dispatched, [
    ['segment-command', 'show-in-workspace', '/src/value'],
    ['segment-command', 'copy-path', '/L1/v1'],
    ['segment-command', 'open', '/L1/v1'],
    ['segment-command', 'show-in-workspace', '/L1/v1']]);
  command('logram#/L1/v1#in', { cmd: 'trace' });
  command('logram#/L1/v1#in', { cmd: 'unbind' });
  assert.deepEqual(f.rpcs, [['logram#/L1/v1#in', 'trace'], ['logram#/L1/v1#in', 'unbind']]);
});

function configRows(bus = 0, sda = 'SDA', scl = null) {
  return [bus, sda, scl].map((value, index) => ({ name: ['TwiNr', 'SdaPin', 'SclPin'][index], label: ['TWI', 'SDA', 'SCL'][index],
    position: index + 1, value, text: value == null ? '<unset>' : String(value), format: null, editable: true,
    ...(value == null ? { error: 'required constructor argument is unset' } : {}) }));
}
for(const constructorRows of [configRows(0, null, 0), configRows(1, 'SDA_ALIAS', 'SCL'), configRows(12, 21, 22)]) {
  test(`constructor rows ${constructorRows[0].text} render below header without phantom ports`, async () => {
    const f = packetFixture();
    Object.assign(f.block, { name: 'RenamedController', height: 4, width: 8, icon: '/api/icons/LPLC/TwiMaster.svg', constructorRows });
    f.send({ type: 'evnt.add', ...f.block });
    const sceneModule = await load(new URL('../../Output/www/ide/components/logram-scene.js', import.meta.url));
    const { buildScene, blockGeometry } = sceneModule.namespace;
    const geometry = blockGeometry(f.block);
    const icon = find(f.doc, 'class="block-icon"');
    assert.equal(binding(icon, ' href='), f.block.icon);
    const oneRow = blockGeometry({ x: 0, y: 0, width: 1, height: 1 });
    assert.equal(oneRow.y1 - oneRow.y0, ICON_SIZE, 'an icon fills the body of a one-row block');
    assert.equal(CELL - ICON_SIZE, 2, 'blocks on adjacent rows keep 1 px each');
    assert.equal(binding(icon, ' width='), ICON_SIZE);
    assert.equal(binding(icon, ' x=') + ICON_SIZE / 2, (geometry.x0 + geometry.x1) / 2);
    assert.equal(binding(icon, ' y=') + ICON_SIZE / 2, geometry.anchorY);
    const labels = [...templates(f.doc.render())].filter((node) => node.strings.join('').includes('class="constructor-value"'));
    assert.equal(labels.length, 3);
    labels.forEach((label, index) => {
      assert.ok(label.values.includes(constructorRows[index].label));
      assert.ok(label.values.includes(constructorRows[index].text));
      assert.equal(binding(label, 'text-anchor="end" x='), geometry.x1 - TEXT_GAP);
      assert.equal(binding(label, '<text x='), geometry.x0 + TEXT_GAP);
    });
    assert.equal(binding(find(f.doc, '<rect class="block-body '), ' height='), 3 * CELL + ICON_SIZE);
    assert.equal(buildScene(f.doc.rows).pins.length, 0);
    for(const name of ['pin-hit', 'pin-constant', 'constructor-title', 'constructor-divider']) {
      assert.equal(find(f.doc, `class="${name}"`), undefined);
    }
  });
}

for(const type of ['evnt.add', 'evnt.upd']) {
  test(`constructor values and icon update through ${type} without changing geometry`, () => {
    const f = packetFixture();
    Object.assign(f.block, { height: 4, constructorRows: configRows(1, 21, 22), icon: '/api/icons/LPLC/TwiMaster.svg' });
    f.send({ type: 'evnt.add', ...f.block });
    const constructorRows = configRows(0, 'SDA_ALIAS');
    const row = type === 'evnt.add' ? f.block : { vid: f.block.vid };
    f.send({ type, ...row, constructorRows, icon: '/ide/icons/ty_topic.png' });
    const labels = [...templates(f.doc.render())].filter((node) => node.strings.join('').includes('class="constructor-value"'));
    assert.ok(labels[1].values.includes('SDA_ALIAS'));
    assert.ok(labels[2].values.includes('<unset>'));
    assert.equal(binding(find(f.doc, 'class="block-icon"'), ' href='), '/ide/icons/ty_topic.png');
    assert.equal(binding(find(f.doc, '<rect class="block-body '), ' height='), 3 * CELL + ICON_SIZE);
    assert.deepEqual(f.doc.rows.find((row) => row.vid === f.block.vid).constructorRows, constructorRows);
    assert.deepEqual(f.commits, []);
    assert.deepEqual(f.rpcs, []);
  });
}

test('configuration values survive movement and disappear when a replacement omits them', () => {
  const f = packetFixture();
  const constructorRows = configRows(0, 0, 'SCL');
  f.send({ type: 'evnt.add', ...f.block, height: 4, constructorRows });
  f.send({ type: 'evnt.upd', vid: f.block.vid, x: 8, y: 7 });
  assert.deepEqual(f.doc.rows.find((row) => row.vid === f.block.vid).constructorRows, constructorRows);
  f.send({ type: 'evnt.add', ...f.block });
  assert.equal(find(f.doc, 'class="constructor-value"'), undefined);
  assert.equal(Object.hasOwn(f.doc.rows.find((row) => row.vid === f.block.vid), 'constructorRows'), false);
});

test('configuration presentation can be explicitly cleared by a null patch', () => {
  const f = packetFixture();
  f.send({ type: 'evnt.add', ...f.block, height: 4, constructorRows: configRows(0, 0, 4) });
  assert.ok(find(f.doc, 'class="constructor-value"'));
  f.send({ type: 'evnt.upd', vid: f.block.vid, constructorRows: null });
  assert.equal(find(f.doc, 'class="constructor-value"'), undefined);
  assert.equal(f.doc.rows.find((row) => row.vid === f.block.vid).constructorRows, null);
});

for(const type of ['evnt.add', 'evnt.upd']) {
  test(`constructor labels update via ${type} and Tick ports remain below their section`, () => {
    const f = packetFixture('5');
    f.block.name = 'Configured';
    f.block.height = 3;
    f.block.constructorArgs = ['Seed: 7'];
    f.pin.pinIndex = 2;
    f.send({ type: 'evnt.add', ...f.block });
    f.send({ type: 'evnt.add', ...f.pin });
    assert.equal(binding(find(f.doc, 'class="constructor-argument"'), ' y='), (f.block.y + 1) * CELL + TEXT_BASELINE);
    assert.equal(binding(find(f.doc, 'class="pin-constant"'), ' y='), (f.block.y + 2) * CELL);
    assert.equal(binding(find(f.doc, 'class="constructor-divider"'), '\n            y1='), (f.block.y + 1.5) * CELL);
    const row = type === 'evnt.add' ? f.block : { vid: f.block.vid };
    f.send({ type, ...row, constructorArgs: ['Seed: 9'] });
    assert.ok(find(f.doc, 'class="constructor-argument"').values.includes('Seed: 9'));
    assert.equal(binding(find(f.doc, 'class="pin-constant"'), ' y='), (f.block.y + 2) * CELL);
    assert.deepEqual(f.commits, []);
    assert.deepEqual(f.rpcs, []);
  });
}

test('constructor labels survive position patches and disappear when a replacement omits them', () => {
  const f = packetFixture();
  f.send({ type: 'evnt.add', ...f.block, height: 3, constructorArgs: ['First: 1', 'Second: 0'] });
  f.send({ type: 'evnt.upd', vid: f.block.vid, x: 8, y: 7 });
  const label = find(f.doc, 'class="constructor-argument"');
  assert.ok(label.values.includes('First: 1'));
  assert.equal(binding(label, ' y='), (7 + 1) * CELL + TEXT_BASELINE);
  f.send({ type: 'evnt.add', ...f.block });
  assert.equal(find(f.doc, 'class="constructor-argument"'), undefined);
  assert.equal(Object.hasOwn(f.doc.rows.find((row) => row.vid === f.block.vid), 'constructorArgs'), false);
});

for(const value of [[], null]) {
  test(`constructor labels can be explicitly cleared by a ${JSON.stringify(value)} patch`, () => {
    const f = packetFixture();
    f.send({ type: 'evnt.add', ...f.block, constructorArgs: ['Seed: 7'] });
    assert.ok(find(f.doc, 'class="constructor-argument"'));
    f.send({ type: 'evnt.upd', vid: f.block.vid, constructorArgs: value });
    assert.equal(find(f.doc, 'class="constructor-argument"'), undefined);
    assert.deepEqual(f.doc.rows.find((row) => row.vid === f.block.vid).constructorArgs, value);
  });
}

test('blocks without constructor metadata keep their original presentation', () => {
  const f = packetFixture('5');
  f.send({ type: 'evnt.add', ...f.block });
  f.send({ type: 'evnt.add', ...f.pin });
  assert.equal(find(f.doc, 'class="constructor-title"'), undefined);
  assert.equal(find(f.doc, 'class="constructor-argument"'), undefined);
  assert.equal(binding(find(f.doc, 'class="pin-constant"'), ' y='), (f.block.y + f.pin.pinIndex) * CELL);
});

test('unlinked input label is gray, pin-centered and editable even when unset', () => {
  const f = fixture();
  const label = find(f.doc, 'class="pin-constant"');
  assert.equal(binding(label, ' y='), (f.block.y + f.pin.pinIndex) * CELL);
  assert.ok(label.strings.join('').includes('dominant-baseline="middle"'));
  assert.ok(label.values.includes('…'));
  assert.match(X13LogramDocument.styles.strings.join(''), /\.pin-constant\s*\{[^}]*fill:\s*#6b7280/);
  assert.equal(find(f.doc, 'class="pin-trace"'), undefined);
  const down = event({});
  binding(label, '@pointerdown=')(down);
  assert.equal(down.stopped, true);
  const editor = edit(f);
  assert.equal(f.doc.constantState.y, 70);
  assert.equal(editor.input.focused, true);
  assert.equal(editor.input.selected, true);
  assert.deepEqual(f.commits, []);
});

for(const [text, expected] of [['0', 0], ['-17', -17], ['3.5', 3.5], ['.25', 0.25], ['-2.5e-3', -0.0025]]) {
  test(`Enter commits ${text} as a number`, async () => {
    const f = fixture();
    const editor = edit(f);
    editor.input.value = text;
    await editor.key('Enter');
    assert.deepEqual(f.commits, [[f.pin.vid, expected]]);
    assert.equal(f.doc.constantState, null);
    await editor.blur();
    assert.equal(f.commits.length, 1);
  });
}

for(const text of ['', 'abc', 'NaN', 'Infinity', '1e309', '0x10', '1,5']) {
  test(`invalid numeric draft ${JSON.stringify(text)} is not saved`, async () => {
    const f = fixture('5');
    const editor = edit(f);
    editor.input.value = text;
    await editor.key('Enter');
    assert.deepEqual(f.commits, []);
    assert.ok(f.doc.constantState);
    assert.ok(editor.input.validationMessage);
    assert.equal(editor.input.reported, true);
    await editor.blur();
    assert.equal(f.doc.constantState, null);
    assert.deepEqual(f.commits, []);
  });
}

test('leaving a changed valid value saves it', async () => {
  const f = fixture('5');
  const editor = edit(f);
  editor.input.value = '-1.25';
  await editor.blur();
  assert.deepEqual(f.commits, [[f.pin.vid, -1.25]]);
  assert.equal(f.doc.constantState, null);
});

test('Escape cancels and typing Delete/Backspace cannot delete diagram elements', async () => {
  const f = fixture('5');
  f.doc.selected = { type: 'element', vids: new Set([f.block.vid]) };
  const editor = edit(f);
  editor.input.value = '9';
  for(const key of ['Delete', 'Backspace']) {
    await editor.key(key);
    f.doc.onKeyDown({ key });
  }
  assert.deepEqual(f.rpcs, []);
  await editor.key('Escape');
  await editor.blur();
  assert.equal(f.doc.constantState, null);
  assert.deepEqual(f.commits, []);
});

test('unchanged unset and boolean values are not silently converted to zero or numbers', async () => {
  for(const value of ['', 'true', 'false']) {
    const f = fixture(value);
    const editor = edit(f);
    await editor.key('Enter');
    assert.deepEqual(f.commits, []);
    assert.equal(f.doc.constantState, null);
  }
});

test('a newly linked or removed input cancels the editor', async () => {
  for(const removed of [false, true]) {
    const f = fixture('5');
    const editor = edit(f);
    editor.input.value = '8';
    if(removed) f.doc.rows = [f.block];
    else f.pin.constantEditable = false;
    f.doc.willUpdate(new Map([['rows', []]]));
    assert.equal(f.doc.constantState, null);
    await editor.key('Enter');
    assert.deepEqual(f.commits, []);
    assert.equal(find(f.doc, 'class="pin-constant"'), undefined);
  }
});

test('failed commits retain the editor and show the server error', async () => {
  const f = fixture('5');
  f.doc.api.commit = async () => { throw new Error('Input is linked'); };
  const editor = edit(f);
  editor.input.value = '7';
  await editor.key('Enter');
  assert.ok(f.doc.constantState);
  assert.equal(f.doc.constantState.saving, false);
  assert.equal(editor.input.value, '7');
  assert.equal(editor.input.validationMessage, 'Input is linked');
});

test('Enter and blur do not duplicate an in-flight commit', async () => {
  const f = fixture();
  let complete;
  f.doc.api.commit = (vid, value) => {
    f.commits.push([vid, value]);
    return new Promise((resolve) => { complete = resolve; });
  };
  const editor = edit(f);
  editor.input.value = '3';
  const pending = editor.key('Enter');
  await editor.key('Enter');
  await editor.blur();
  assert.equal(f.commits.length, 1);
  complete();
  await pending;
  assert.equal(f.doc.constantState, null);
});

test('regular Logram trace labels and variable-style elements do not get the editor', () => {
  const f = fixture('5');
  f.doc.view = 'logram';
  f.pin.trace = true;
  assert.equal(find(f.doc, 'class="pin-constant"'), undefined);
  assert.equal(binding(find(f.doc, 'class="pin-trace"'), ' y='), (f.block.y + f.pin.pinIndex) * CELL - TRACE_RISE);
  f.doc.view = 'lplc';
  f.doc.rows = [{ ...f.block, editor: 'LogramVariable', constantEditable: true, displayValue: '5' }];
  f.doc.willUpdate(new Map([['rows', []]]));
  assert.equal(find(f.doc, 'class="pin-constant"'), undefined);
});

test('ViewStore retains eligibility and value changes without affecting legacy rows', () => {
  const store = new ViewStore();
  const row = { vid: 'lplc#/dev/node/pa1/F1/in.B', editor: 'LogramPin', level: 2 };
  store.add({ ...row, constantEditable: true, displayValue: '' });
  assert.equal(store.rows[0].constantEditable, true);
  assert.equal(store.rows[0].displayValue, '');
  store.update({ vid: row.vid, constantEditable: false, sourceVid: 'lplc#/dev/node/pa1/A1/out.Q' });
  assert.equal(store.rows[0].constantEditable, false);
  store.update({ vid: row.vid, constantEditable: true, displayValue: '3.5', sourceVid: '' });
  assert.equal(store.rows[0].constantEditable, true);
  assert.equal(store.rows[0].displayValue, '3.5');
  store.add({ ...row, constantEditable: false });
  assert.equal(store.rows[0].constantEditable, false);
  assert.equal(Object.hasOwn(store.rows[0], 'displayValue'), false);
  store.add(row);
  assert.equal(Object.hasOwn(store.rows[0], 'constantEditable'), false);
});

test('zoom keeps its on-screen range whatever the cell size: 9..90 px per cell, opening 1:1', async () => {
  const { LogramViewport } = (await load(new URL('../../Output/www/ide/components/logram-viewport.js', import.meta.url))).namespace;
  const box = { getBoundingClientRect: () => ({ left: 0, top: 0, width: 400, height: 300 }) };
  const viewport = new LogramViewport({ addController() {}, requestUpdate() {}, renderRoot: { querySelector: () => box } });
  assert.equal(viewport.scale, 1, 'a diagram opens 1:1, icons at their own size');
  viewport.zoomBy(1000);
  assert.ok(Math.abs(viewport.scale * CELL - 90) < 1e-9);
  viewport.zoomBy(1e-6);
  assert.ok(Math.abs(viewport.scale * CELL - 9) < 1e-9);
  viewport.reset();
  assert.equal(viewport.scale, 1, 'Reset view returns to 1:1');
});

test('LPLC output trace renders beside the output without an inline editor', () => {
  const f = fixture('5');
  const output = { vid: f.block.vid + '/out.Q', editor: 'LogramPin', name: 'Q', pinDirection: 'out', pinIndex: 0, trace: true, displayValue: '12.5' };
  f.doc.rows.push(output);
  f.doc.willUpdate(new Map([['rows', []]]));
  const trace = find(f.doc, 'class="pin-trace"');
  assert.ok(trace.values.includes('12.5'));
  assert.equal(binding(trace, 'text-anchor='), 'start');
  assert.equal(binding(trace, ' y='), f.block.y * CELL - TRACE_RISE, 'above its own output row, as in regular Logram');
  assert.ok(find(f.doc, 'class="pin-constant"'), 'input constant editor remains available');
  output.trace = false;
  assert.equal(find(f.doc, 'class="pin-trace"'), undefined);
});

test('LPLC hardware Pin uses the existing variable-row output trace label', () => {
  const f = fixture();
  f.doc.rows = [{ ...f.block, editor: 'LogramVariable', name: 'ANALOG_PA0', trace: true, displayValue: '17' }];
  f.doc.willUpdate(new Map([['rows', []]]));
  const trace = find(f.doc, 'class="pin-trace"');
  assert.ok(trace.values.includes('17'));
  assert.ok(trace.strings.join('').includes('text-anchor="start"'));
  assert.equal(find(f.doc, 'class="pin-constant"'), undefined);
});

test('LPLC trace value patches and explicit off preserve existing routes', () => {
  const store = new ViewStore();
  const vid = 'lplc#/dev/node/Logic/OUT_PA5';
  const sourceVid = 'lplc#/dev/node/Logic/A1/out.Q';
  store.add({ vid, editor: 'LogramVariable', level: 1, trace: false, displayValue: '' });
  store.update({ vid, sourceVid, sourceLocal: true, sourcePath: [{ x: 2, y: 3 }, { x: 4, y: 3 }] });
  store.update({ vid, trace: true, displayValue: '0' });
  assert.equal(store.rows[0].trace, true);
  assert.equal(store.rows[0].displayValue, '0');
  const route = store.rows[0].sourcePath;
  store.update({ vid, trace: true, displayValue: '3.5' });
  assert.equal(store.rows[0].sourceVid, sourceVid);
  assert.equal(store.rows[0].sourcePath, route);
  store.update({ vid, trace: false, displayValue: '' });
  assert.equal(store.rows[0].trace, false);
  assert.equal(store.rows[0].displayValue, '');
  assert.equal(store.rows[0].sourceVid, sourceVid);
});

// Кнопки корня схемы приходят с сервера готовыми (buttons строки холста): клиент не знает имён действий PLC.
const BUTTONS = [
  { cmd: 'action:Test.Build', text: 'Build program', hint: 'Compile', icon: '/ide/icons/plc_build.svg', group: 'Program', pressed: true, color: '#8080ff' },
  { cmd: 'action:Test.Run', text: 'Run', icon: '/ide/icons/plc_run.svg', group: 'Program', pressed: false },
  { cmd: 'action:Test.Start', text: 'Start PLC', icon: '/ide/icons/plc_start.svg', group: 'PLC', pressed: false },
  { cmd: 'action:Test.Stop', text: 'Stop PLC', hint: 'Stop', group: 'PLC', pressed: true },
];

function buttonsFixture(buttons = BUTTONS) {
  const f = fixture('5');
  f.canvas = { vid: 'lplc#/dev/node/Logic', editor: 'LogramCanvas', level: 0, value: 2, buttons };
  f.doc.rows = [f.canvas, ...f.doc.rows];
  f.doc.willUpdate(new Map([['rows', []]]));
  return f;
}

function canvasButtons(f) {
  const controls = find(f.doc, 'class="action-controls"');
  const element = new X13ActionButtons();
  element.compact = binding(controls, '.compact=');
  element.buttons = binding(controls, '.buttons=');
  element.rpc = binding(controls, '.rpc=');
  return element;
}
function buttonNodes(element, kind) {
  return [...templates(element.render())].filter((node) => node.strings.join('').includes(`class="${kind} `));
}

test('the canvas shows the root row buttons as icons grouped as the server declared them', () => {
  const element = canvasButtons(buttonsFixture());
  assert.equal(element.compact, true);
  const groups = [...templates(element.render())].filter((node) => node.strings.join('').includes('role="group"'));
  assert.deepEqual(groups.map((group) => binding(group, 'aria-label=')), ['Program', 'PLC']);
  const buttons = buttonNodes(element, 'icon-button');
  assert.deepEqual(buttons.map((button) => [binding(button, 'aria-label='), binding(button, 'class="icon-button '),
    binding(button, 'aria-pressed='), binding(button, 'title=')]), [
    ['Build program', 'pressed', 'true', 'Compile'],
    ['Run', '', 'false', 'Run'],
    ['Start PLC', '', 'false', 'Start PLC'],
    ['Stop PLC', 'pressed', 'true', 'Stop'],
  ]);
  assert.deepEqual({ ...binding(buttons[0], 'style=') }, { color: '#8080ff' });
  assert.deepEqual({ ...binding(buttons[3], 'style=') }, {}, 'pressed without a color keeps the CSS default');
  const icon = [...templates(buttons[0])].find((node) => node.strings.join('').includes('class="icon"'));
  assert.deepEqual({ ...binding(icon, 'style=') }, { '--icon': 'url("/ide/icons/plc_build.svg")' });
  assert.equal(buttons[3].values.at(-1), 'S', 'a button without an icon shows the first letter of its text');
});

test('canvas buttons send their commands to the program root', async () => {
  const f = buttonsFixture();
  for(const button of buttonNodes(canvasButtons(f), 'icon-button')) {
    const click = event({});
    binding(button, '@click=')(click);
    assert.equal(click.prevented, true);
    assert.equal(click.stopped, true);
  }
  await Promise.resolve();
  assert.deepEqual(f.rpcs, BUTTONS.map((button) => [f.canvas.vid, button.cmd]));
  assert.deepEqual(f.commits, []);
});

test('outside the canvas the buttons are plain text commands in declaration order', () => {
  const element = new X13ActionButtons();
  element.buttons = BUTTONS;
  const buttons = [...templates(element.render())].filter((node) => node.strings.join('').includes('class="text-button"'));
  assert.deepEqual(buttons.map((button) => [button.values.at(-1), binding(button, 'title=')]), [
    ['Build program', 'Compile'],
    ['Run', 'Run'],
    ['Start PLC', 'Start PLC'],
    ['Stop PLC', 'Stop'],
  ]);
  assert.ok(buttons.every((button) => !/pressed|style=/.test(button.strings.join(''))), 'Inspector buttons show no pressed state');
  assert.equal(find(element, 'role="group"'), undefined);
});

test('canvas buttons follow Reset view with spacing between groups', () => {
  const f = buttonsFixture();
  const document = f.doc.render();
  const index = document.values.findIndex((value) => value?.strings?.join('').includes('class="action-controls"'));
  assert.ok(index >= 0);
  assert.match(document.strings[index], /title="Reset view">⟲<\/button>\s*$/);
  assert.match(document.strings[index + 1], /^\s*<\/div>/);
  assert.match(X13LogramDocument.styles.strings.join(''), /\.action-controls\s*\{\s*margin-top:\s*12px/);
  const css = [...templates(X13ActionButtons.styles)].map((t) => t.strings.join('')).join('');
  assert.match(css, /\.compact\s*\{\s*gap:\s*12px/);
});

test('a canvas without buttons shows no action controls and inline constants stay available', () => {
  const f = buttonsFixture();
  edit(f);
  assert.ok(f.doc.constantState);
  assert.ok(find(f.doc, 'class="action-controls"'));
  f.doc.rows = f.doc.rows.map((row) => row === f.canvas ? { ...row, buttons: null } : row);
  assert.equal(find(f.doc, 'class="action-controls"'), undefined);
  f.doc.rows = f.doc.rows.filter((row) => row.editor !== 'LogramCanvas');
  assert.equal(find(f.doc, 'class="action-controls"'), undefined);
});

test('canvas action failures are handled without an unhandled rejection', async () => {
  const f = buttonsFixture();
  const warnings = [];
  const original = context.console;
  context.console = { ...console, warn: (...args) => warnings.push(args) };
  try {
    f.doc.api.rpc = async () => { throw new Error('Device unavailable'); };
    await binding(find(f.doc, 'class="action-controls"'), '.rpc=')('action:Test.Run');
    assert.equal(warnings.length, 1);
    assert.equal(warnings[0][2], f.canvas.vid);
    assert.match(warnings[0][3].message, /unavailable/);
  }
  finally { context.console = original; }
});

test('ViewStore keeps the canvas buttons and canvas replacement keeps its descendants', () => {
  const f = buttonsFixture();
  const store = new ViewStore();
  store.add(f.canvas);
  store.add({ ...f.block, level: 1 });
  store.add({ ...f.pin, level: 2 });
  const toggled = BUTTONS.map((button) => ({ ...button, pressed: !button.pressed }));
  store.update({ vid: f.canvas.vid, buttons: toggled });
  assert.equal(store.rows[0].buttons, toggled);
  store.add({ ...f.canvas, buttons: BUTTONS, value: 1 });
  assert.equal(store.rows[0].buttons, BUTTONS);
  assert.equal(store.rows[0].value, 1);
  assert.equal(store.rows.length, 3);
  f.doc.rows = store.rows;
  f.doc.willUpdate(new Map([['rows', []]]));
  assert.ok(find(f.doc, 'class="action-controls"'));
  store.add({ vid: f.canvas.vid, editor: 'LogramCanvas', level: 0 });
  assert.equal(Object.hasOwn(store.rows[0], 'buttons'), false);
});

test('opening a program sends no command from the client: Build on open is the server onOpen action', () => {
  const f = buttonsFixture();
  f.doc.updated(new Map([['rows', []], ['view', 'logram'], ['api', null]]));
  f.doc.render();
  f.doc.updated(new Map([['rows', []]]));
  assert.deepEqual(f.rpcs, []);
});