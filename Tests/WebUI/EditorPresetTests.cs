///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using X13.LogramPLC;
using X13.Repository;
using X13.WebUI;
using JSC = NiL.JS.Core;

namespace X13.Tests {
  /// <summary>Вид строк из описаний типов: пресет редактора /$YS/TYPES/Editor/&lt;имя&gt; разворачивается в базовый
  /// редактор, варианты и параметры; кнопки - из Action; многострочный ребёнок - из Children родителя.</summary>
  /// <remarks>Пресеты и типы MQTT_SN - настоящий LPLC.xst из сборки MQTT_SN.</remarks>
  [TestFixture]
  public class EditorPresetTests : RepoTestBase {
    private Topic _dev;

    [SetUp]
    public void SetUpDevice() {
      using(var rs = typeof(LP_Tree).Assembly.GetManifestResourceStream(LP_Tree.TYPES_RESOURCE)) {
        using(var reader = new StreamReader(rs)) {
          Xst.Import(reader, null);
        }
      }
      _dev = root.Get("/dev/d");
      _dev.SetField("editor", Str("MsStatus"));
      _dev.SetState(JsLib.ParseJson("{\"st\":1,\"via\":\"gw\"}"));
      Tick();
    }

    /// <summary>Топик с редактором-пресетом получает базовый редактор, варианты источника и параметры пресета.</summary>
    [Test]
    public void TopicRow_ExpandsThePreset() {
      ViewRowDto row = new RowProjector("workspace", root, _ => false).BuildTopicRow(_dev);
      using(Assert.EnterMultipleScope()) {
        Assert.That(row.Editor, Is.EqualTo("Status"));
        Assert.That(row.OptionsKey, Is.EqualTo("MsStatus"));
        Assert.That(row.Options.Select(o => o.Value.AsString("label", null)), Is.EqualTo(new[] { "offline", "online", "sleep" }));
        Assert.That(JsLib.Stringify(row.EditorArgs), Is.EqualTo("{\"valueField\":\"st\",\"noteField\":\"via\"}"));
        Assert.That(row.Value.AsInt("st", -1), Is.EqualTo(1));
      }
    }

    /// <summary>Редактор без пресета остаётся как был, без параметров.</summary>
    [Test]
    public void TopicRow_WithoutPresetIsUnchanged() {
      Topic plain = root.Get("/dev/n");
      plain.SetField("editor", Str("Integer"));
      plain.SetState(Num(5));
      Tick();
      ViewRowDto row = new RowProjector("workspace", root, _ => false).BuildTopicRow(plain);
      using(Assert.EnterMultipleScope()) {
        Assert.That(row.Editor, Is.EqualTo("Integer"));
        Assert.That(row.EditorArgs, Is.Null);
        Assert.That(row.Options, Is.Null);
      }
    }

    /// <summary>Корень панели State отправляет клиенту базовый редактор, варианты и editorArgs.</summary>
    [Test]
    public void StateRoot_SendsTheExpandedPreset() {
      var sent = new List<JSC.JSObject>();
      using(var state = new StateTreeController(sent.Add, new ViewTargetRegistry(), _dev, "inspstate")) {
        state.SendRoot();
      }
      JSC.JSObject dto = sent.Single(d => d.AsString("vid", null) == "inspstate#/dev/d");
      using(Assert.EnterMultipleScope()) {
        Assert.That(dto.AsString("editor", null), Is.EqualTo("Status"));
        Assert.That(dto.AsString("editorArgs.valueField", null), Is.EqualTo("st"));
        Assert.That(dto["options"].Count(), Is.EqualTo(3));
      }
    }

    /// <summary>Корень State несёт кнопки действий типа без нажатости: её показывает только холст LPLC.</summary>
    [Test]
    public void StateRoot_SendsTheActionButtonsWithoutPressedState() {
      Topic pa0 = root.Get("/dev/d/pa0");
      pa0.SetField("type", Str("Ext/DevicePLC"));
      pa0.SetState(Num(1));
      Tick();
      var sent = new List<JSC.JSObject>();
      using(var state = new StateTreeController(sent.Add, new ViewTargetRegistry(), pa0, "inspstate")) {
        state.SendRoot();
        JSC.JSValue buttons = sent.Single(d => d.AsString("vid", null) == "inspstate#/dev/d/pa0")["buttons"];
        using(Assert.EnterMultipleScope()) {
          Assert.That(buttons.Select(b => b.Value.AsString("group", null) + ":" + b.Value.AsString("text", null)),
            Is.EqualTo(new[] { "Program:Build program", "Program:Run", "PLC:Start PLC", "PLC:Stop PLC" }));
          Assert.That(buttons.Any(b => b.Value["pressed"].Defined || b.Value["color"].Defined), Is.False);
        }

        sent.Clear();
        pa0.SetState(Num(2));
        Tick();
        Tick();
        JSC.JSObject updated = sent.Last(d => d.AsString("type", null) == "evnt.upd");
        Assert.That(updated["buttons"].Defined, Is.False, "смена State кнопки не пересылает");
      }
    }

    /// <summary>Ребёнок, которого тип родителя описывает в Children с multiline, получает в панели Children вид value -
    /// и у документа самого pa0, и глубже; прочие дети - нет. Запись без default и manifest не пункт Add.</summary>
    [Test]
    public void ChildrenRow_IsMultilineWhenTheParentTypeSaysSo() {
      root.Get("/$YS/TYPES/Core/Boolean").SetState(JsLib.ParseJson("{\"default\":false}"));
      Topic pa0 = root.Get("/dev/d/pa0");
      pa0.SetField("type", Str("Ext/DevicePLC"));
      pa0.Get("src").SetState(Str("x = 1;"));
      pa0.Get("other").SetState(Str("y"));
      Tick();

      var sent = new List<JSC.JSObject>();
      using(var children = new InspectorChildrenViewProvider(sent.Add, new ViewTargetRegistry())) {
        children.Expand("inspchildren#/dev/d/pa0", true);
      }
      var nested = new List<JSC.JSObject>();
      using(var children = new InspectorChildrenViewProvider(nested.Add, new ViewTargetRegistry())) {
        children.Expand("inspchildren#/dev/d", true);
        children.Expand("inspchildren#/dev/d/pa0", true);
      }
      using(Assert.EnterMultipleScope()) {
        Assert.That(EditorView(sent, "inspchildren#/dev/d/pa0/src"), Is.EqualTo("value"));
        Assert.That(EditorView(sent, "inspchildren#/dev/d/pa0/other"), Is.Null);
        Assert.That(EditorView(nested, "inspchildren#/dev/d/pa0/src"), Is.EqualTo("value"));
        Assert.That(EditorView(nested, "inspchildren#/dev/d/pa0"), Is.Null);
        Assert.That(MenuBuilder.ResolveAddActions(pa0).Keys, Is.EqualTo(new[] { "Boolean" }), "меню Add - запасной Core, как без Children");
      }
    }

    private static string EditorView(List<JSC.JSObject> sent, string vid) {
      JSC.JSObject row = sent.Last(d => d.AsString("type", null) == "evnt.add" && d.AsString("vid", null) == vid);
      return row.AsString("editorView", null);
    }
  }
}
