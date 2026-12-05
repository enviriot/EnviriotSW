import { LitElement, html, css, styleMap } from '../../lib/lit-all.min.js';

// Кнопки объявленных действий топика - поле строки buttons (сервер: Helpers/ActionButtons.cs).
// Команда, подпись, иконка, группа и нажатость приходят готовыми: клиент не знает ни имён действий,
// ни того, что значат состояние и поля плагина. Обычный вид - текстовые кнопки в строку (Inspector),
// compact - иконки столбцами по группам с нажатостью (холст LPLC).
export class X13ActionButtons extends LitElement {
  static properties = {
    buttons: { attribute: false },
    compact: { type: Boolean, reflect: true },
  };

  static styles = css`
    :host { display: inline-flex; }
    .row { display: inline-flex; gap: 2px; margin-left: 4px; }
    .text-button {
      background: #fff;
      border: 1px solid #94a3b8;
      border-radius: 3px;
      color: #334155;
      cursor: pointer;
      flex: 0 0 auto;
      font: inherit;
      font-size: 11px;
      line-height: 16px;
      padding: 1px 6px;
    }
    .text-button:hover { background: #eef2f7; }
    .text-button:active { background: #dde5ee; }
    .compact, .group { display: flex; flex-direction: column; gap: 4px; }
    .compact { gap: 12px; }
    .icon-button {
      align-items: center;
      background: #fff;
      border: 1px solid #aebccd;
      border-radius: 3px;
      box-sizing: border-box;
      color: #aebccd;
      cursor: pointer;
      display: flex;
      font-size: 11px;
      height: 26px;
      justify-content: center;
      padding: 0;
      width: 26px;
    }
    .icon-button.pressed { color: #334155; }
    /* Иконка - маска цвета текста, чтобы нажатость меняла её цвет, а не только рамку. */
    .icon {
      background-color: currentColor;
      display: block;
      height: 16px;
      width: 16px;
      -webkit-mask: var(--icon) center / contain no-repeat;
      mask: var(--icon) center / contain no-repeat;
    }
  `;

  constructor() {
    super();
    this.buttons = [];
    this.compact = false;
    this.rpc = () => {};
  }

  render() {
    const buttons = Array.isArray(this.buttons) ? this.buttons.filter(isButton) : [];
    if(!buttons.length) return html``;
    if(!this.compact) return html`<span class="row">${buttons.map((button) => this.#renderText(button))}</span>`;
    return html`
      <div class="compact">
        ${groupButtons(buttons).map(([group, items]) => html`
          <div class="group" role="group" aria-label=${group}>${items.map((button) => this.#renderIcon(button))}</div>`)}
      </div>`;
  }

  // Нажатость показывает только компактный вид (холст LPLC); текстовые кнопки - просто команды.
  #renderText(button) {
    return html`
      <button type="button" class="text-button" title=${button.hint || button.text}
        @click=${(e) => this.#onClick(e, button.cmd)}>${button.text}</button>`;
  }

  // Нажатая кнопка не блокируется: состояние может быть устаревшим, и команда всё равно отправляется.
  #renderIcon(button) {
    const pressed = button.pressed === true;
    const style = styleMap(pressed && button.color ? { color: button.color } : {});
    const content = button.icon
      ? html`<span class="icon" style=${styleMap({ '--icon': `url("${String(button.icon).replace(/"/g, '%22')}")` })}></span>`
      : button.text.slice(0, 1);
    return html`
      <button type="button" class="icon-button ${pressed ? 'pressed' : ''}" style=${style} aria-pressed=${pressed ? 'true' : 'false'}
        title=${button.hint || button.text} aria-label=${button.text} @click=${(e) => this.#onClick(e, button.cmd)}>${content}</button>`;
  }

  #onClick(e, cmd) {
    e.preventDefault();
    e.stopPropagation();
    this.rpc(cmd);
  }
}

function isButton(button) {
  return !!button && typeof button.cmd === 'string' && typeof button.text === 'string';
}

// Группы в порядке первого появления; кнопки внутри группы - в порядке объявления.
export function groupButtons(buttons) {
  const groups = new Map();
  for(const button of buttons) {
    const group = typeof button.group === 'string' ? button.group : '';
    if(!groups.has(group)) groups.set(group, []);
    groups.get(group).push(button);
  }
  return [...groups];
}

customElements.define('x13-action-buttons', X13ActionButtons);
