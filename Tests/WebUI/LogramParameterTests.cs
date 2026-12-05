///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using X13.Repository;
using X13.WebUI;
using JSC = NiL.JS.Core;

namespace X13.Tests {
  /// <summary>Параметры блоков Logram: строки над пинами, их меню и запись set-param.</summary>
  /// <remarks>Типы блоков - настоящий base.xst из сборки сервера: проверяется и разметка cdr каталога
  /// Timer, и то, что WebUI читает её так же, как схему конструкторов LogramPLC. Блоки создаются тем же
  /// add-block, что и с диаграммы, поэтому у них есть все обязательные дети шаблона.
  /// <para>Контроллер настоящий, подменяется только отправка; без post он работает на месте.</para></remarks>
  [TestFixture]
  public class LogramParameterTests : RepoTestBase {
    private const string View = "logram";
    private const string Diagram = "/L1";
    private readonly List<JSC.JSObject> _sent = new List<JSC.JSObject>();
    private LogramViewProvider _provider;
    private LogramGraphController _graph;
    private Topic _delay;

    [SetUp]
    public void LogramParameterTestsSetUp() {
      _sent.Clear();
      using(var rs = typeof(Repo).Assembly.GetManifestResourceStream("X13.Repository.base.xst")) {
        using(var reader = new StreamReader(rs)) {
          Xst.Import(reader, null);
        }
      }
      root.Get(Diagram).SetField("type", Str("Core/Logram"));
      Tick();
      _provider = new LogramViewProvider(_sent.Add);
      AssertOk(Rpc(Diagram, "add-block:LoBlock/Timer/Delay", "{\"top\":2,\"left\":3}"));
      _delay = root.Get(Diagram + "/A01", false);
      _delay.Get("OnDelay").SetState(Num(1500));
      Tick();
    }

    [TearDown]
    public void LogramParameterTestsTearDown() {
      if(_graph != null) {
        _graph.Dispose();
        _graph = null;
      }
      if(_provider != null) {
        _provider.Dispose();
        _provider = null;
      }
    }

    /// <summary>Задержки Delay - строки 1 и 2 над пинами; пины сдвинуты под них, блок вырос.</summary>
    [Test]
    public void Snapshot_TimerParametersAreRowsAbovePins() {
      Open();
      JSC.JSValue block = Added(_delay.path);
      Assert.That(Rows(block).Select(r => r.AsString("name", null)), Is.EqualTo(new[] { "OnDelay", "OffDelay" }));
      Assert.That(Row(block, "OnDelay").AsInt("position", 0), Is.EqualTo(1));
      Assert.That(Row(block, "OnDelay").AsString("text", null), Is.EqualTo("1500"));
      Assert.That(Row(block, "OffDelay").AsString("text", null), Is.EqualTo("0"));
      Assert.That(Row(block, "OffDelay").AsBool("editable", false), Is.True);
      Assert.That(block.Field("configurationError").Defined, Is.False);
      // Строка 0 - заголовок с иконкой, 1..2 - параметры, пины начинаются с 3: In/Q - 3, NQ - 4.
      Assert.That(block.AsInt("height", 0), Is.EqualTo(5));
      Assert.That(Added(_delay.path + "/In").AsInt("pinIndex", -1), Is.EqualTo(3));
      Assert.That(Added(_delay.path + "/Q").AsInt("pinIndex", -1), Is.EqualTo(3));
      Assert.That(Added(_delay.path + "/NQ").AsInt("pinIndex", -1), Is.EqualTo(4));
      Assert.That(Added(_delay.path + "/OnDelay"), Is.Null, "параметр - строка блока, а не пин");
    }

    /// <summary>Новое значение параметра пересылает строку блока и только её.</summary>
    [Test]
    public void Value_ParameterChangeResendsTheBlockRow() {
      Open();
      _sent.Clear();
      _delay.Get("OnDelay").SetState(Num(2000));
      Tick();
      Assert.That(Row(Added(_delay.path), "OnDelay").AsString("text", null), Is.EqualTo("2000"));
      Assert.That(_sent.Select(f => Text(f, "vid")), Is.EqualTo(new[] { Vid(_delay.path) }));
    }

    /// <summary>Меню числового параметра открывает ввод с текущим значением; Set value пишет число.</summary>
    [Test]
    public void SetParam_StoresATypedNumberAndRejectsText() {
      MenuItemDto edit = Menu(_delay.path + "/OnDelay").Single(i => i.Cmd == LogramPaletteBuilder.EditParameterCmd);
      Assert.That(edit.Enabled, Is.True);
      Assert.That(edit.Args.AsString("text", null), Is.EqualTo("1500"));
      Assert.That(edit.Args.AsString("name", null), Is.EqualTo("OnDelay"));

      AssertOk(Rpc(_delay.path + "/OnDelay", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\" 2500 \"}"));
      JSC.JSValue state = _delay.Get("OnDelay").GetState();
      Assert.That(state.IsNumber, Is.True);
      Assert.That((double)state, Is.EqualTo(2500));

      Assert.That(Rpc(_delay.path + "/OnDelay", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\"2.5s\"}").ErrorCode, Is.EqualTo("logram_parameter_invalid"));
      Assert.That((double)_delay.Get("OnDelay").GetState(), Is.EqualTo(2500));
    }

    /// <summary>Значение, приходящее по связи, нельзя переписать с диаграммы.</summary>
    [Test]
    public void BoundParameterIsReadonlyInRowMenuAndRpc() {
      _delay.Get("OffDelay").SetField("Logram.bind", Str("/src"));
      Tick();
      Open();
      Assert.That(Row(Added(_delay.path), "OffDelay").AsBool("editable", true), Is.False);
      MenuItemDto edit = Menu(_delay.path + "/OffDelay").Single(i => i.Cmd == LogramPaletteBuilder.EditParameterCmd);
      Assert.That(edit.Enabled, Is.False);
      Assert.That(edit.Hint, Is.EqualTo("Bound to /src"));
      Assert.That(Rpc(_delay.path + "/OffDelay", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\"5\"}").ErrorCode, Is.EqualTo("logram_parameter_readonly"));
      root.Get("/src");
      Assert.That(Menu(_delay.path + "/OffDelay")[0].Children.Single(i => i.Cmd == "show-in-workspace").Args.AsString("path", null),
        Is.EqualTo("/src"), "Show in Workspace ведёт к внешнему источнику, как у входа pin-а");
    }

    /// <summary>Время будильника показывается и вводится по местным часам сервера, на дату прежнего значения.</summary>
    [Test]
    public void AlarmClockTimeIsShownAndEnteredAsLocalTime() {
      AssertOk(Rpc(Diagram, "add-block:LoBlock/Timer/AlarmClock", "{\"top\":10,\"left\":3}"));
      Topic alarm = root.Get(Diagram + "/A02", false);
      alarm.Get("OnTime").SetState(JsExtLib.Context.ProxyValue(new DateTime(2026, 11, 20, 6, 30, 0, DateTimeKind.Local)));
      Tick();
      Open();
      Assert.That(Row(Added(alarm.path), "OnTime").AsString("text", null), Is.EqualTo("06:30:00"));
      Assert.That(Menu(alarm.path + "/OnTime").Single(i => i.Cmd == LogramPaletteBuilder.EditParameterCmd).Args.AsString("text", null), Is.EqualTo("06:30:00"));

      _sent.Clear();
      AssertOk(Rpc(alarm.path + "/OnTime", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\"7:05\"}"));
      DateTime stored;
      Assert.That(LogramParameters.TryTime(alarm.Get("OnTime").GetState(), out stored), Is.True);
      Assert.That(stored, Is.EqualTo(new DateTime(2026, 11, 20, 7, 5, 0)));
      Assert.That(Row(Added(alarm.path), "OnTime").AsString("text", null), Is.EqualTo("07:05:00"));

      Assert.That(Rpc(alarm.path + "/OnTime", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\"25:00\"}").ErrorCode, Is.EqualTo("logram_parameter_invalid"));
    }

    /// <summary>Отсутствующий топик параметра показывается как unset и создаётся записью по шаблону.</summary>
    [Test]
    public void MissingParameterIsCreatedFromTheTemplate() {
      Topic bare = root.Get(Diagram + "/b2");
      bare.SetField("type", Str("LoBlock/Timer/Delay"));
      Tick();
      Open();
      Assert.That(Row(Added(bare.path), "OffDelay").AsString("text", null), Is.EqualTo("<unset>"));
      Assert.That(Menu(bare.path + "/OffDelay")[0].Children.Where(i => i.Cmd == "open" || i.Cmd == "show-in-workspace").Select(i => i.Enabled),
        Is.EqualTo(new[] { false, false }), "навигировать к отсутствующему топику некуда");

      AssertOk(Rpc(bare.path + "/OffDelay", LogramPaletteBuilder.SetParameterCmd, "{\"text\":\"300\"}"));
      Topic created = bare.Get("OffDelay", false);
      Assert.That(created, Is.Not.Null);
      Assert.That((double)created.GetState(), Is.EqualTo(300));
      Assert.That(created.GetField("attr").AsInt(0), Is.EqualTo(69), "манифест из Children.OffDelay.manifest");
      Assert.That(Row(Added(bare.path), "OffDelay").AsString("text", null), Is.EqualTo("300"));
      Assert.That(Menu(bare.path + "/OffDelay")[0].Children.Where(i => i.Cmd == "open" || i.Cmd == "show-in-workspace").Select(i => i.Enabled),
        Is.EqualTo(new[] { true, true }));
    }

    /// <summary>Boolean выбирается пунктами false/true; отмечен текущий.</summary>
    [Test]
    public void BooleanParameterOffersFalseAndTrue() {
      Topic block = SyntheticBlock("{\"Children\":{\"In\":{\"ddr\":-1},\"Inv\":{\"cdr\":1,\"label\":\"Invert\",\"default\":false}}}");
      block.Get("Inv").SetState(new NiL.JS.BaseLibrary.Boolean(true));
      Tick();
      List<MenuItemDto> items = Menu(block.path + "/Inv").Where(i => i.Cmd == LogramPaletteBuilder.SetParameterCmd).ToList();
      Assert.That(items.Select(i => i.Text), Is.EqualTo(new[] { "false", "true" }));
      Assert.That(items.Select(i => i.Checked), Is.EqualTo(new[] { false, true }));

      AssertOk(Rpc(block.path + "/Inv", LogramPaletteBuilder.SetParameterCmd, JsLib.Stringify(items[0].Args)));
      Assert.That(block.Get("Inv").GetState().AsBool(true), Is.False);
    }

    /// <summary>Ошибки разметки описания видны на блоке, а ошибочная запись строкой не становится.</summary>
    [Test]
    public void SchemaErrorsAreReportedOnTheBlock() {
      Topic block = SyntheticBlock("{\"Children\":{\"A\":{\"ddr\":-1,\"cdr\":3},\"P\":{\"cdr\":1,\"default\":0},"
        + "\"R\":{\"cdr\":1,\"default\":0},\"S\":{\"cdr\":\"x\",\"default\":0},\"src\":{\"default\":\"\"}}}");
      Open();
      JSC.JSValue row = Added(block.path);
      Assert.That(Rows(row).Select(r => r.AsString("name", null)), Is.EqualTo(new[] { "P" }), "служебный src без cdr не показывается");
      string error = row.AsString("configurationError", null);
      Assert.That(error, Does.Contain("A: a pin cannot be a parameter"));
      Assert.That(error, Does.Contain("R: duplicate cdr row"));
      Assert.That(error, Does.Contain("S: cdr must be 0..255"));
    }

    private Topic SyntheticBlock(string typeState) {
      root.Get("/$YS/TYPES/LoBlock/Test/T").SetState(JsLib.ParseJson(typeState));
      Topic block = root.Get(Diagram + "/t1");
      block.SetField("type", Str("LoBlock/Test/T"));
      root.Get(Diagram + "/t1/In");
      Tick();
      return block;
    }
    private void Open() {
      _graph = new LogramGraphController(_sent.Add, root.Get(Diagram, false), View);
      _graph.Open();
    }
    private ViewOpResult Rpc(string path, string cmd, string args = null) {
      ViewOpResult r = _provider.ExecuteRpc(Vid(path), cmd, args == null ? null : JsLib.ParseJson(args));
      Tick();
      return r;
    }
    private List<MenuItemDto> Menu(string path) {
      List<MenuItemDto> items;
      AssertOk(_provider.BuildMenu(Vid(path), out items));
      return items;
    }
    private static void AssertOk(ViewOpResult r) {
      Assert.That(r.Ok, Is.True, r.ErrorCode + ": " + r.ErrorMessage);
    }
    private static string Vid(string path) {
      return View + "#" + path;
    }
    private JSC.JSObject Added(string path) {
      return _sent.LastOrDefault(f => Text(f, "type") == ViewMessageTypes.EvntAdd && Text(f, "vid") == Vid(path));
    }
    private static IEnumerable<JSC.JSValue> Rows(JSC.JSValue row) {
      return row.Field("constructorRows").Select(r => r.Value);
    }
    private static JSC.JSValue Row(JSC.JSValue row, string name) {
      return Rows(row).Single(r => r.AsString("name", null) == name);
    }
    private static string Text(JSC.JSObject frame, string key) {
      JSC.JSValue v = frame[key];
      return v == null ? null : v.Value as string;
    }
  }
}
