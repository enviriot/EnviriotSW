import { LitElement, html, css } from '../../lib/lit-all.min.js';

export class X13DisplayEditor extends LitElement {
  static properties = {
    view: {},
    readonly: { type: Boolean, reflect: true },
    selected: { type: Boolean, reflect: true },
    state: { attribute: false },
  };

  static styles = css`
    :host {
      display: inline-flex;
      max-width: 100%;
      vertical-align: middle;
    }
    .display {
      align-items: center;
      border-radius: 0;
      box-sizing: border-box;
      color: #334155;
      display: inline-flex;
      gap: 4px;
      min-height: 24px;
      min-width: 0;
      overflow: hidden;
      padding: 0 4px;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    :host([selected]) .display { background: #fff; }
    .invalid { color: #c2410c; }
    .link-like { color: #1d4ed8; text-decoration: underline; text-underline-offset: 2px; }
    .badge {
      border-radius: 6px;
      display: inline-block;
      flex: 0 0 auto;
      height: 12px;
      width: 12px;
    }
    .unknown { background: #64748b; }
    .text { overflow: hidden; text-overflow: ellipsis; }
    .via { color: #000; font-weight: bold; }
  `;

  constructor(options = {}) {
    super();
    this.view = options.view || 'value';
    this.commit = typeof options.commit === 'function' ? options.commit : () => {};
    this.rpc = typeof options.rpc === 'function' ? options.rpc : () => {};
    this.readonly = true;
    this.selected = false;
    this.state = undefined;
  }

  renderDisplay(content, classes = '') {
    return html`<span class="display ${classes}">${content}</span>`;
  }
}

export class X13VersionEditor extends X13DisplayEditor {
  render() {
    const text = legacyPrefixedText(this.state, '¤VR');
    if(text !== null) return this.renderDisplay(html`<span class="text">${text}</span>`);
    return this.renderDisplay(html`<span class="text">###-##</span>`, 'invalid');
  }
}

function legacyPrefixedText(value, prefix) {
  if(typeof value !== 'string' || !value.startsWith(prefix)) return null;
  return value.slice(prefix.length);
}

customElements.define('x13-version-editor', X13VersionEditor);
