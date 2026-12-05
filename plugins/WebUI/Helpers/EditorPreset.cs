///<remarks>This file is part of the <see cref="https://github.com/enviriot">Enviriot</see> project.<remarks>
using JSC = NiL.JS.Core;
using X13.Repository;

namespace X13.WebUI.Helpers {
  /// <summary>Редактор строки после разворачивания пресета /$YS/TYPES/Editor/&lt;имя&gt;.</summary>
  /// <remarks>Пресет - базовый редактор клиента с параметрами: State вида {"editor":"Status","enum":"MsStatus",...}.
  /// Имя редактора в топиках и каталоге остаётся прежним, а клиент получает базовый редактор, источник
  /// вариантов enum и остальные поля пресета как editorArgs. Так плагин описывает вид своего состояния данными,
  /// без собственного клиентского редактора. Пресет одноуровневый: пресет пресета не разворачивается.</remarks>
  internal sealed class EditorPreset {
    internal const string Root = "/$YS/TYPES/Editor";

    /// <summary>Базовый редактор; без пресета - исходное имя.</summary>
    public string Editor;
    /// <summary>Источник вариантов из пресета или null.</summary>
    public string Enum;
    /// <summary>Остальные поля пресета для клиента или null.</summary>
    public JSC.JSValue Args;

    internal static EditorPreset Of(string editor) {
      EditorPreset result = new EditorPreset() { Editor = editor };
      if(string.IsNullOrWhiteSpace(editor) || !Topic.IsValidName(editor)) return result;
      Topic folder = Topic.root.Get(Root, false);
      Topic presetTopic = folder == null ? null : folder.Get(editor, false);
      if(presetTopic == null) return result;
      JSC.JSValue state = presetTopic.GetState();
      string baseEditor = state.AsString("editor", null);
      if(string.IsNullOrWhiteSpace(baseEditor) || baseEditor == editor) return result;
      result.Editor = baseEditor;
      result.Enum = state.AsString("enum", null);
      JSC.JSObject args = null;
      foreach(var kv in state) {
        if(kv.Key == "editor" || kv.Key == "enum") continue;
        if(args == null) args = JSC.JSObject.CreateObject();
        args[kv.Key] = kv.Value;
      }
      result.Args = args;
      return result;
    }
  }
}
