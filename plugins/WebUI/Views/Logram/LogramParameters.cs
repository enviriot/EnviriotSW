///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using JSC = NiL.JS.Core;
using JSL = NiL.JS.BaseLibrary;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using X13.Plc;
using X13.Repository;
using X13.WebUI.Helpers;

namespace X13.WebUI {
  /// <summary>Вид значения параметра блока Logram: по нему значение показывается и разбирается введённый текст.</summary>
  internal enum LogramParameterKind { Unknown, Number, Boolean, String, Time }

  /// <summary>Параметр блока Logram - дочерний топик без ddr, которому описание типа задало строку cdr.</summary>
  internal sealed class LogramParameter {
    internal string Name;
    internal string Label;
    internal string Format;
    internal int Position;
    /// <summary>Вид по описанию; Unknown - вид определяется текущим значением топика.</summary>
    internal LogramParameterKind Kind;
    /// <summary>Запись Children.&lt;имя&gt; описания - шаблон, по которому создаётся отсутствующий топик.</summary>
    internal JSC.JSValue Template;
  }

  /// <summary>Параметр у конкретного блока: топик, показываемый текст и возможность правки.</summary>
  internal sealed class LogramParameterValue {
    /// <summary>null - дочернего топика нет.</summary>
    internal Topic Topic;
    internal LogramParameterKind Kind;
    internal string Text;
    /// <summary>Начальный текст поля ввода; разбирается обратно <see cref="LogramParameters.TryParse"/>.</summary>
    internal string EditText;
    internal bool Editable;
    /// <summary>Почему значение нельзя править; null - можно.</summary>
    internal string Reason;
    internal string Error;
  }

  /// <summary>Параметры блока Logram, показываемые строками над пинами, как аргументы конструктора LogramPLC.</summary>
  /// <remarks>Параметр выбирается явно: запись Children.&lt;имя&gt; описания без ddr с полем cdr - позицией
  /// строки 1..255 (0 скрывает). label и format читаются так же, как в схеме конструкторов LogramPLC, и
  /// format применяется тем же <see cref="ConstructorResolver.Display(ConstructorArgument, JSC.JSValue, out string)"/>.
  /// Неявных позиций нет: служебный ребёнок без cdr (например, Func.src) строкой не становится.
  /// <para>Значение - State дочернего топика, а не поле Manifest блока. Его читает код блока, поэтому
  /// правка с диаграммы - обычная запись State, и когда блок её применит, решает сам блок.</para></remarks>
  internal sealed class LogramParameters {
    private static readonly Regex NumberPattern = new Regex(@"^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$", RegexOptions.CultureInvariant);
    private static readonly Regex TimePattern = new Regex(@"^(\d{1,2}):(\d{2})(?::(\d{2})(?:\.(\d{1,3}))?)?$", RegexOptions.CultureInvariant);

    internal readonly List<LogramParameter> Items = new List<LogramParameter>();
    /// <summary>Ошибки описания; такие записи строкой не показываются.</summary>
    internal readonly List<string> Errors = new List<string>();

    internal LogramParameter Find(string name) {
      return Items.FirstOrDefault(p => p.Name == name);
    }

    internal static LogramParameters Of(Topic block) {
      Topic type = block == null ? null : TypeHelper.ResolveTypeTopic(block.GetField("type").AsString(null));
      // Field, а не индексатор: у узла группировки под /$YS/TYPES состояние Undefined.
      return Read(type == null ? JSC.JSValue.NotExists : type.GetState().Field("Children"));
    }

    internal static LogramParameters Read(JSC.JSValue children) {
      var result = new LogramParameters();
      if(!children.IsObject()) return result;
      var positions = new HashSet<int>();
      foreach(var entry in children) {
        JSC.JSValue d = entry.Value;
        JSC.JSValue cdr = d.Field("cdr");
        if(!cdr.Defined) continue;
        try {
          double row = cdr.IsNumber ? (double)cdr : -1;
          if(double.IsNaN(row) || row < 0 || row >= ConstructorSchema.MaxRows || row != Math.Floor(row)) throw new FormatException("cdr must be 0..255");
          if(d.AsInt("ddr", 0) != 0) throw new FormatException("a pin cannot be a parameter");
          if(!Topic.IsValidName(entry.Key)) throw new FormatException("invalid parameter name");
          if(row == 0) continue;
          string label = Text(d, "label") ?? entry.Key;
          string format = Text(d, "format");
          if(label.Length > ConstructorSchema.MaxText || format != null && format.Length > ConstructorSchema.MaxText) throw new FormatException("label/format too long");
          if(!positions.Add((int)row)) throw new FormatException("duplicate cdr row");
          result.Items.Add(new LogramParameter {
            Name = entry.Key, Label = label, Format = format, Position = (int)row, Template = d,
            Kind = string.Equals(d.AsString("manifest.editor", null), "Time", StringComparison.Ordinal) ? LogramParameterKind.Time : KindOf(d.Field("default")),
          });
        }
        catch(FormatException ex) {
          result.Errors.Add(entry.Key + ": " + ex.Message);
        }
      }
      result.Items.Sort((a, b) => a.Position.CompareTo(b.Position));
      return result;
    }

    private static string Text(JSC.JSValue descriptor, string key) {
      JSC.JSValue value = descriptor.Field(key);
      if(!value.Defined) return null;
      if(value.ValueType != JSC.JSValueType.String) throw new FormatException(key + " must be a string");
      return value.Value as string;
    }

    internal static LogramParameterKind KindOf(JSC.JSValue value) {
      if(value.IsNullOrUndefined()) return LogramParameterKind.Unknown;
      if(value.Value is JSL.Date) return LogramParameterKind.Time;
      if(value.IsNumber) return LogramParameterKind.Number;
      if(value.ValueType == JSC.JSValueType.Boolean) return LogramParameterKind.Boolean;
      if(value.ValueType == JSC.JSValueType.String) return LogramParameterKind.String;
      return LogramParameterKind.Unknown;
    }

    internal static LogramParameterValue Describe(Topic block, LogramParameter parameter) {
      Topic topic = block.Get(parameter.Name, false);
      JSC.JSValue value = topic == null ? JSC.JSValue.NotExists : topic.GetState();
      bool unset = value.IsNullOrUndefined();
      var result = new LogramParameterValue {
        Topic = topic,
        Kind = parameter.Kind != LogramParameterKind.Unknown ? parameter.Kind : KindOf(value),
        EditText = string.Empty,
      };
      DateTime time;
      if(result.Kind == LogramParameterKind.Time && !unset) {
        // Время показывается по часам сервера: по ним же блок ставит будильник (setAlarm).
        if(TryTime(value, out time)) {
          result.Text = result.EditText = time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        } else {
          result.Text = ConstructorResolver.Display(new ConstructorArgument { Name = parameter.Name }, value);
          result.Error = "value is not a time";
        }
      } else {
        string error;
        result.Text = ConstructorResolver.Display(new ConstructorArgument { Name = parameter.Name, Label = parameter.Label, Format = parameter.Format }, value, out error);
        result.Error = error;
        if(!unset) {
          LogramParameterKind actual = KindOf(value);
          if(result.Kind != LogramParameterKind.Unknown && actual != result.Kind) result.Error = "value is not " + KindName(result.Kind);
          if(actual == result.Kind) result.EditText = EditTextOf(value);
        }
      }
      string bind = topic == null ? null : topic.GetField("Logram.bind").AsString(null);
      if(result.Kind == LogramParameterKind.Unknown) result.Reason = "Unknown value type";
      else if(topic != null && topic.CheckAttribute(Topic.Attribute.Readonly)) result.Reason = "Readonly";
      else if(!string.IsNullOrEmpty(bind)) result.Reason = "Bound to " + bind;
      result.Editable = result.Reason == null;
      return result;
    }

    private static string KindName(LogramParameterKind kind) {
      switch(kind) {
      case LogramParameterKind.Number: return "a number";
      case LogramParameterKind.Boolean: return "a Boolean";
      case LogramParameterKind.String: return "a string";
      default: return "a time";
      }
    }

    private static string EditTextOf(JSC.JSValue value) {
      if(value.IsNumber) return ((double)value).ToString("R", CultureInfo.InvariantCulture);
      if(value.ValueType == JSC.JSValueType.Boolean) return (bool)value ? "true" : "false";
      return value.AsString(string.Empty);
    }

    /// <summary>Местное время значения: Date или строка ISO 8601.</summary>
    internal static bool TryTime(JSC.JSValue value, out DateTime local) {
      local = default(DateTime);
      if(value == null) return false;
      if(value.Value is JSL.Date date) {
        try {
          DateTime dt = date.ToDateTime();
          local = dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt;
          return true;
        }
        catch(ArgumentException) {
          return false;  // Invalid Date
        }
      }
      string text = value.AsString(null);
      DateTimeOffset parsed;
      if(text == null || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out parsed)) return false;
      local = parsed.LocalDateTime;
      return true;
    }

    /// <summary>Разбирает введённый текст в значение указанного вида.</summary>
    /// <param name="current">Текущее значение: время ставится на его дату, иначе - на сегодняшнюю.</param>
    internal static bool TryParse(LogramParameterKind kind, string text, JSC.JSValue current, out JSC.JSValue value, out string error) {
      value = null;
      error = null;
      if(text == null) {
        error = "A text value is required";
        return false;
      }
      string trimmed = text.Trim();
      switch(kind) {
      case LogramParameterKind.Number:
        double number;
        if(!NumberPattern.IsMatch(trimmed) || !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
          || double.IsInfinity(number) || double.IsNaN(number)) {
          error = "Expected a finite number";
          return false;
        }
        value = number == Math.Floor(number) && number >= int.MinValue && number <= int.MaxValue ? new JSL.Number((int)number) : new JSL.Number(number);
        return true;
      case LogramParameterKind.Boolean:
        if(string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)) value = new JSL.Boolean(true);
        else if(string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase)) value = new JSL.Boolean(false);
        else {
          error = "Expected true or false";
          return false;
        }
        return true;
      case LogramParameterKind.String:
        value = new JSL.String(text);
        return true;
      case LogramParameterKind.Time:
        Match m = TimePattern.Match(trimmed);
        int hours = m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
        int minutes = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : -1;
        int seconds = m.Success && m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        int milliseconds = m.Success && m.Groups[4].Success ? int.Parse(m.Groups[4].Value.PadRight(3, '0'), CultureInfo.InvariantCulture) : 0;
        if(hours < 0 || hours > 23 || minutes < 0 || minutes > 59 || seconds > 59) {
          error = "Expected a time H:mm[:ss[.fff]]";
          return false;
        }
        DateTime date;
        // Год 1001 - маркер «текущего времени» из шаблонов каталога, а не настоящая дата.
        if(!TryTime(current, out date) || date.Year == 1001) date = DateTime.Today;
        value = JsExtLib.Context.ProxyValue(new DateTime(date.Year, date.Month, date.Day, hours, minutes, seconds, milliseconds, DateTimeKind.Local));
        return true;
      default:
        error = "Unknown value type";
        return false;
      }
    }
  }
}
