///<remarks>This file is part of the <see cref="https://github.com/enviriot">Enviriot</see> project.<remarks>
using JSC = NiL.JS.Core;
using JSL = NiL.JS.BaseLibrary;
using X13.Repository;

namespace X13.WebUI.Helpers {
  /// <summary>Кнопки редактора топика - объявленные действия с полем button.</summary>
  /// <remarks>Запись Action описывает и пункт меню, и кнопку: button - имя группы, pressed - условие, при котором
  /// кнопка показана нажатой, onOpen - вызвать действие при открытии документа (LplcViewProvider.Open).
  /// Нажатость вычисляется здесь, по State или полю манифеста, поэтому клиент не знает, что значат состояние
  /// и поля плагина. Без color нажатая кнопка берёт цвет варианта enum со значением is - того же источника,
  /// которым строка раскрашивает состояние. Нажатая кнопка не блокируется: состояние может быть устаревшим.
  /// Нажатость показывает только холст LPLC; кнопкам Inspector она не передаётся.</remarks>
  internal static class ActionButtons {
    /// <summary>Массив кнопок {cmd, text, icon, hint, group[, pressed, color]} в порядке объявления; null - кнопок нет.</summary>
    /// <param name="withPressed">Вычислять ли pressed и color.</param>
    internal static JSC.JSValue Of(Topic topic, bool withPressed) {
      JSL.Array buttons = null;
      JSC.JSValue options = null;
      bool optionsResolved = false;
      int index = 0;
      foreach(MenuBuilder.ActionEntry action in MenuBuilder.ResolveActions(topic)) {
        string group = action.Descriptor.AsString("button", null);
        if(string.IsNullOrWhiteSpace(group)) continue;

        JSC.JSObject button = JSC.JSObject.CreateObject();
        button["cmd"] = "action:" + action.Name;
        string text = action.Descriptor.AsString("text", null);
        button["text"] = string.IsNullOrWhiteSpace(text) ? action.Name : text;
        string icon = MenuBuilder.ResolveMenuIcon(action.Descriptor.AsString("icon", null), action.Name, action.SourcePath);
        if(!string.IsNullOrEmpty(icon)) button["icon"] = icon;
        string hint = action.Descriptor.AsString("hint", null);
        if(!string.IsNullOrWhiteSpace(hint)) button["hint"] = hint;
        button["group"] = group;

        if(withPressed) {
          JSC.JSValue pressed = action.Descriptor["pressed"];
          bool isPressed = IsPressed(topic, pressed);
          button["pressed"] = isPressed;
          if(isPressed) {
            string color = pressed.AsString("color", null);
            if(string.IsNullOrWhiteSpace(color)) {
              if(!optionsResolved) {
                options = StatusOptions(topic);
                optionsResolved = true;
              }
              color = OptionBackground(options, pressed["is"]);
            }
            if(!string.IsNullOrWhiteSpace(color)) button["color"] = color;
          }
        }

        if(buttons == null) buttons = new JSL.Array();
        buttons[index++] = button;
      }
      return buttons;
    }

    // "state": путь в State ("" - само значение), "manifest": путь поля манифеста; сравнение - по JSON с is.
    private static bool IsPressed(Topic topic, JSC.JSValue pressed) {
      if(!pressed.IsObject()) return false;
      JSC.JSValue expected = pressed["is"];
      if(expected == null || !expected.Defined) return false;
      string statePath = pressed.AsString("state", null);
      string manifestPath = pressed.AsString("manifest", null);
      JSC.JSValue actual;
      if(statePath != null) actual = topic.GetState().Field(statePath);
      else if(!string.IsNullOrWhiteSpace(manifestPath)) actual = topic.GetField(manifestPath);
      else return false;
      return JsonTreeRowHelpers.JsonEquals(actual, expected);
    }

    // Тот же выбор источника enum, что у строки топика (RowProjector.BuildTopicRow).
    private static JSC.JSValue StatusOptions(Topic topic) {
      EditorPreset preset = EditorPreset.Of(EditorHelper.Resolve(topic));
      return EnumHelper.ResolveOptionsForSource(EnumHelper.Resolve(topic, preset.Editor) ?? preset.Enum);
    }

    private static string OptionBackground(JSC.JSValue options, JSC.JSValue value) {
      if(!options.IsObject() || value == null || !value.Defined || value.IsNull || value.IsObject()) return null;
      string key = value.ToString();
      foreach(var kv in options) {
        JSC.JSValue optionValue = kv.Value["value"];
        if(optionValue.Defined && optionValue.ToString() == key) return kv.Value.AsString("background", null);
      }
      return null;
    }
  }
}
