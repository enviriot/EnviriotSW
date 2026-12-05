import '../../lib/stringformat.min.js';

export function formatConstructorValue(value, format) {
  if(value === null || value === undefined) return { text: '<unset>', error: null };
  const fallback = String(value);
  if(fallback.length > 256) return { text: fallback.slice(0, 255) + '…', error: 'Display value is too long' };
  if(format === null || format === undefined) return { text: fallback, error: null };
  try {
    if(typeof format !== 'string' || format.length > 256) throw new Error('Format is too long');
    const token = /(?:[^{}]+|\{\{|\}\}|\{0(?:,\s*(-?\d{1,3}))?(?::([dDxXfFeEgG])(\d{1,2})?)?\})/y;
    let offset = 0;
    while(offset < format.length) {
      token.lastIndex = offset;
      const match = token.exec(format);
      if(!match || Math.abs(Number(match[1]) || 0) > 256 || Number(match[3]) > 16) throw new Error('Unsupported composite format');
      offset = token.lastIndex;
    }
    if(typeof value === 'string') return { text: fallback, error: null };
    const text = String.format(format, value);
    if(text.length > 256) throw new Error('Formatted value is too long');
    return { text, error: null };
  } catch(error) {
    return { text: fallback, error: String(error?.message || error) };
  }
}

export function parseConstructorValue(text) {
  const value = String(text).trim();
  if(value === 'true') return true;
  if(value === 'false') return false;
  if(/^[A-Za-z_][A-Za-z0-9_]*$/.test(value) && !/^(?:NaN|Infinity|undefined|null)$/.test(value)) return value;
  if(!/^-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?$/.test(value)) throw new Error('Expected a finite number, Boolean, or device constant');
  const number = Number(value);
  if(!Number.isFinite(number)) throw new Error('Expected a finite number');
  return number;
}

// Состояние для редактора Status. options - варианты источника enum в виде, который отдаёт сервер
// ({value, label, title, background}); у объекта-источника value - строковый ключ, у массива - индекс,
// поэтому сравнение строковое. args - параметры пресета: valueField выбирает ключ из объектного
// значения ({st, via}), noteField - текст заметки. Значение, которого нет среди вариантов, - unknown.
export function resolveStatus(value, options, args) {
  const isObject = value !== null && typeof value === 'object';
  const valueField = typeof args?.valueField === 'string' ? args.valueField : null;
  const noteField = typeof args?.noteField === 'string' ? args.noteField : null;
  const key = valueField && isObject ? value[valueField] : value;
  const note = noteField && isObject && typeof value[noteField] === 'string' ? value[noteField] : '';
  const item = Array.isArray(options) && key !== undefined && key !== null && typeof key !== 'object'
    ? options.find((option) => option && String(option.value) === String(key))
    : undefined;
  if(!item) return { known: false, label: 'unknown', title: '', background: '', note };
  return { known: true, label: String(item.label ?? key), title: item.title || '', background: item.background || '', note };
}
