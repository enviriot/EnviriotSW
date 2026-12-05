import { html, styleMap } from '../../lib/lit-all.min.js';
import { X13DisplayEditor } from './display-editors.js';
import './action-buttons.js';
import { resolveStatus } from '../services/value-format.js';

// Общий редактор состояния: значок с цветом и подпись варианта из источника enum, рядом - заметка.
// Что считать состоянием и откуда брать заметку, задают параметры пресета (/$YS/TYPES/Editor/<имя>),
// которые сервер передаёт строке как editorArgs; варианты приходят как options, как у Enum.
// В виде value за заметкой идут кнопки объявленных действий топика (buttons, см. action-buttons.js).
export class X13StatusEditor extends X13DisplayEditor {
  static properties = {
    ...X13DisplayEditor.properties,
    options: { attribute: false },
    editorArgs: { attribute: false },
    buttons: { attribute: false },
  };

  render() {
    const status = resolveStatus(this.state, this.options, this.editorArgs);
    const badge = status.background ? styleMap({ background: status.background }) : styleMap({});
    const note = status.note ? html`<span class="via">${status.note}</span>` : null;
    const buttons = this.view === 'value' && Array.isArray(this.buttons) && this.buttons.length
      ? html`<x13-action-buttons .buttons=${this.buttons} .rpc=${(cmd) => this.rpc(cmd)}></x13-action-buttons>`
      : null;
    return this.renderDisplay(html`
      <span class="badge ${status.background ? '' : 'unknown'}" style=${badge} title=${status.title || status.label}></span>
      <span class="text">${status.label}</span>
      ${note}
      ${buttons}`);
  }
}

customElements.define('x13-status-editor', X13StatusEditor);
