///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using X13.Repository;
using X13.WebUI;
using JSC = NiL.JS.Core;

namespace X13.Tests {
  /// <summary>Trace у переменной лограммы: что контроллер отправляет клиенту и что предлагает меню.</summary>
  /// <remarks>Переменная - это один топик с двумя точками, а не блок с пинами, поэтому её строка и есть
  /// её пиновая строка: она одна несёт и цвет, и метку значения. Прежде Trace существовал только для
  /// пинов блока, и три разных места об этом знали по-разному - меню не предлагало пункт, снимок не
  /// отправлял поле, а живое обновление гасило его флагом supportsTrace.
  /// <para>Контроллер берётся настоящий, подменяется только отправка: список кадров и есть то, что
  /// увидел бы браузер. Очередь движка не подменяется - без post контроллер работает на месте.</para>
  /// <para>Значения 42 и 43 выбраны нарочно: у них один и тот же цвет (ColorForValue, оба больше нуля),
  /// поэтому кадр на изменение значения может появиться только из-за displayValue.</para></remarks>
  [TestFixture]
  public class LogramTraceTests : RepoTestBase {
    private const string View = "logram";
    private readonly List<JSC.JSObject> _sent = new List<JSC.JSObject>();
    private LogramGraphController _graph;
    private Topic _traced;
    private Topic _plain;
    private Topic _block;

    [SetUp]
    public void LogramTraceTestsSetUp() {
      _sent.Clear();

      // Блок от переменной отличает только схема пинов в состоянии типового топика: запись Children
      // с ненулевым ddr. У переменной типа нет вовсе - ExecuteAddVariable его не заводит.
      Topic andType = root.Get("/$YS/TYPES/LoBlock/Binary/AND");
      andType.SetState(JsLib.ParseJson("{\"Children\":{\"A\":{\"ddr\":-1},\"Q\":{\"ddr\":1}}}"));

      Topic diagram = root.Get("/L1");
      diagram.SetField("type", Str("Core/Logram"));
      _block = root.Get("/L1/b1");
      _block.SetField("type", Str("LoBlock/Binary/AND"));
      root.Get("/L1/b1/A");
      root.Get("/L1/b1/Q");

      _traced = root.Get("/L1/v1");
      _traced.SetState(Num(42));
      _traced.SetField("Logram.trace", new NiL.JS.BaseLibrary.Boolean(true));
      _traced.SetField("Logram.left", Num(3));
      _traced.SetField("Logram.top", Num(2));

      _plain = root.Get("/L1/v2");
      _plain.SetState(Num(7));
      _plain.SetField("Logram.left", Num(3));
      _plain.SetField("Logram.top", Num(5));
      Tick();

      _graph = new LogramGraphController(_sent.Add, diagram, View);
      _graph.Open();
    }

    [TearDown]
    public void LogramTraceTestsTearDown() {
      if(_graph != null) {
        _graph.Dispose();
        _graph = null;
      }
    }

    /// <summary>Снимок трассируемой переменной несёт флаг и готовую строку значения.</summary>
    [Test]
    public void Snapshot_TracedVariableCarriesTheLabel() {
      JSC.JSObject row = Added(Vid("/L1/v1"));
      Assert.That(row, Is.Not.Null);
      Assert.That(Flag(row, "trace"), Is.True);
      Assert.That(Text(row, "displayValue"), Is.EqualTo("42"));
    }

    /// <summary>У нетрассируемой переменной обоих полей нет вовсе.</summary>
    /// <remarks>Подавление умолчания, как у пиновой строки: выключенный Trace - обычное состояние
    /// почти каждой переменной, и платить за него полем в каждом кадре незачем.</remarks>
    [Test]
    public void Snapshot_UntracedVariableSaysNothingAboutTrace() {
      JSC.JSObject row = Added(Vid("/L1/v2"));
      Assert.That(row, Is.Not.Null);
      Assert.That(Flag(row, "trace"), Is.False);
      Assert.That(Text(row, "displayValue"), Is.Null);
    }

    /// <summary>Перетаскивание не гасит метку.</summary>
    /// <remarks>Тот случай, ради которого поле пришлось добавить именно в SerializeElementRow, а не
    /// оставить на SendTraceUpdate: строка элемента уходит как evnt.add, который ЗАМЕНЯЕТ строку на
    /// клиенте, а x/y входят в ElementFingerprint - то есть после первого же перетаскивания метка
    /// исчезала бы до следующего переключения Trace.</remarks>
    [Test]
    public void Drag_KeepsTheLabelOnTheReplacedRow() {
      _sent.Clear();
      _traced.SetField("Logram.left", Num(9));
      Tick();

      JSC.JSObject row = Added(Vid("/L1/v1"));
      Assert.That(row, Is.Not.Null, "строка пересылается целиком: изменился x");
      Assert.That(Flag(row, "trace"), Is.True);
      Assert.That(Text(row, "displayValue"), Is.EqualTo("42"));
    }

    /// <summary>Новое значение трассируемой переменной доезжает до метки.</summary>
    /// <remarks>Защита от возврата supportsTrace: прежде переменная получала этот флаг равным false,
    /// и displayValue у неё не пересчитывался никогда. Цвет у 42 и 43 один и тот же, поэтому кадр
    /// здесь появляется исключительно из-за изменившейся строки значения.</remarks>
    [Test]
    public void Value_TracedVariableGetsANewDisplayValue() {
      _sent.Clear();
      _traced.SetState(Num(43));
      Tick();

      JSC.JSObject upd = Updated(Vid("/L1/v1"));
      Assert.That(upd, Is.Not.Null);
      Assert.That(Text(upd, "displayValue"), Is.EqualTo("43"));
    }

    /// <summary>Переключение Trace доезжает до клиента и для переменной.</summary>
    [Test]
    public void Toggle_OffRestatesTheFlag() {
      _sent.Clear();
      _traced.SetField("Logram.trace", new NiL.JS.BaseLibrary.Boolean(false));
      Tick();

      JSC.JSObject upd = Updated(Vid("/L1/v1"));
      Assert.That(upd, Is.Not.Null);
      Assert.That(Flag(upd, "trace"), Is.False, "выключение обязано назваться: это единственный кадр о нём");
    }

    /// <summary>Trace есть у pin-ов, включая точки переменной, и нет у тела блока и переменной.</summary>
    /// <remarks>У блока собственное состояние клиенту не отправляется вовсе, поэтому флагу там нечего
    /// было бы показывать; его значения несут пины, у каждого свой Trace. Переменная - один топик с двумя
    /// точками, и её Trace живёт в меню этих точек: vid переменной с полем in/out.</remarks>
    [Test]
    public void Menu_TraceIsOfferedOnPinsOnly() {
      Assert.That(Buttons(LogramPaletteBuilder.BuildElementMenu(_traced)).Any(i => i.Cmd == "trace"), Is.False);
      Assert.That(Buttons(LogramPaletteBuilder.BuildElementMenu(_block)).Any(i => i.Cmd == "trace"), Is.False);

      Assert.That(Buttons(Menu("/L1/v1#out")).Single(i => i.Cmd == "trace").Checked, Is.True);
      Assert.That(Buttons(Menu("/L1/v2#in")).Single(i => i.Cmd == "trace").Checked, Is.False);
      Assert.That(Buttons(LogramPaletteBuilder.BuildPinMenu(root.Get("/L1/b1/Q"))).Single(i => i.Cmd == "trace").Checked, Is.False);
    }

    /// <summary>Open, Show in Workspace, Copy path и Delete - одной верхней строкой toolbar у блока, pin-а и переменной.</summary>
    [Test]
    public void Menu_ToolbarIsTheFirstRowEverywhere() {
      var menus = new Dictionary<string, List<MenuItemDto>> {
        { "block", LogramPaletteBuilder.BuildElementMenu(_block) },
        { "pin", LogramPaletteBuilder.BuildPinMenu(root.Get("/L1/b1/Q")) },
        { "variable", LogramPaletteBuilder.BuildElementMenu(_plain) },
        { "variable pin", Menu("/L1/v2#out") },
      };
      foreach(var menu in menus) {
        Assert.That(menu.Value[0].Kind, Is.EqualTo(MenuItemKind.Toolbar), menu.Key);
        bool pin = menu.Key.EndsWith("pin");
        Assert.That(menu.Value[0].Children.Select(i => i.Cmd), Is.EqualTo(pin
          ? new[] { "open", "show-in-workspace", "copy-path", "trace", "delete" }
          : new[] { "open", "show-in-workspace", "copy-path", "delete" }), menu.Key);
        Assert.That(menu.Value.Skip(1).Any(i => i.Kind == MenuItemKind.Toolbar || i.Cmd == "delete"), Is.False, menu.Key);
      }
    }

    /// <summary>Show in Workspace входной точки переменной ведёт к источнику Logram.bind, выходной - к самой переменной.</summary>
    [Test]
    public void Menu_VariableInputRevealsTheBoundSource() {
      Topic source = root.Get("/src/value");
      _plain.SetField("Logram.bind", Str(source.path));
      Tick();
      Assert.That(Buttons(Menu("/L1/v2#in")).Single(i => i.Cmd == "show-in-workspace").Args.AsString("path", null), Is.EqualTo("/src/value"));
      Assert.That(Buttons(Menu("/L1/v2#out")).Single(i => i.Cmd == "show-in-workspace").Args, Is.Null);

      _plain.SetField("Logram.bind", Str("/missing"));
      Tick();
      Assert.That(Buttons(Menu("/L1/v2#in")).Single(i => i.Cmd == "show-in-workspace").Args, Is.Null, "нет источника - показывается сама переменная");

      List<MenuItemDto> items;
      Assert.That(new LogramViewProvider(_sent.Add).BuildMenu(View + "#/L1/b1#in", out items).ErrorCode, Is.EqualTo("view_target_not_found"), "у блока точек-полей нет");
    }

    /// <summary>Show in Workspace входа блока ведёт к источнику, если это переменная схемы или внешний топик.</summary>
    /// <remarks>Выход блока этой же схемы виден по проводу - тогда args нет, и показывается сам вход, как и без связи.</remarks>
    [Test]
    public void Menu_PinInputRevealsAVariableOrAnOutsideSource() {
      Topic input = root.Get("/L1/b1/A");
      root.Get("/src/value");
      var expected = new Dictionary<string, string> { { "/L1/v1", "/L1/v1" }, { "/src/value", "/src/value" }, { "/L1/b1/Q", null }, { "/missing", null } };
      foreach(var e in expected) {
        input.SetField("Logram.bind", Str(e.Key));
        Tick();
        Assert.That(ShowPath(LogramPaletteBuilder.BuildPinMenu(input)), Is.EqualTo(e.Value), e.Key);
      }
      root.Get("/L1/b1/Q").SetField("Logram.bind", Str("/src/value"));
      Tick();
      Assert.That(ShowPath(LogramPaletteBuilder.BuildPinMenu(root.Get("/L1/b1/Q"))), Is.Null, "выход показывает себя");
    }

    private static string ShowPath(List<MenuItemDto> menu) {
      MenuItemDto show = Buttons(menu).Single(i => i.Cmd == "show-in-workspace");
      return show.Args == null ? null : show.Args.AsString("path", null);
    }

    /// <summary>Disconnect есть у входа pin-а и входной точки переменной и доступен, только пока есть связь.</summary>
    /// <remarks>Тот же unbind, что Del для выделенного провода, но без клавиатуры. У выходов его нет:
    /// провод кончается на входе.</remarks>
    [Test]
    public void Menu_DisconnectOnInputsWhileConnected() {
      Topic input = root.Get("/L1/b1/A");
      Assert.That(Buttons(LogramPaletteBuilder.BuildPinMenu(input)).Single(i => i.Cmd == "unbind").Enabled, Is.False);
      Assert.That(Buttons(LogramPaletteBuilder.BuildPinMenu(root.Get("/L1/b1/Q"))).Any(i => i.Cmd == "unbind"), Is.False);
      Assert.That(Buttons(Menu("/L1/v2#out")).Any(i => i.Cmd == "unbind"), Is.False);

      input.SetField("Logram.bind", Str("/L1/v1"));
      _plain.SetField("Logram.bind", Str("/L1/b1/Q"));
      Tick();
      Assert.That(Buttons(LogramPaletteBuilder.BuildPinMenu(input)).Single(i => i.Cmd == "unbind").Enabled, Is.True);
      Assert.That(Buttons(Menu("/L1/v2#in")).Single(i => i.Cmd == "unbind").Enabled, Is.True);
      Assert.That(Buttons(LogramPaletteBuilder.BuildPinMenu(input)).Single(i => i.Cmd == "unbind").Hint,
        Is.EqualTo(LogramPaletteBuilder.DisconnectButton(false).Hint), "подсказка не зависит от связи");

      var provider = new LogramViewProvider(_sent.Add);
      Assert.That(provider.ExecuteRpc(View + "#/L1/v2#in", "unbind", null).Ok, Is.True);
      Assert.That(provider.ExecuteRpc(View + "#/L1/b1/A", "unbind", null).Ok, Is.True);
      Tick();
      Assert.That(_plain.GetField("Logram.bind").IsNullOrUndefined(), Is.True);
      Assert.That(input.GetField("Logram.bind").IsNullOrUndefined(), Is.True);
    }

    /// <summary>Trace и Delete по vid точки переменной применяются к самой переменной.</summary>
    [Test]
    public void Rpc_VariablePinVidTargetsTheVariable() {
      var provider = new LogramViewProvider(_sent.Add);
      Assert.That(provider.ExecuteRpc(View + "#/L1/v2#in", "trace", null).Ok, Is.True);
      Tick();
      Assert.That(_plain.GetField("Logram.trace").AsBool(false), Is.True);
    }

    private List<MenuItemDto> Menu(string vidPath) {
      List<MenuItemDto> items;
      ViewOpResult result = new LogramViewProvider(_sent.Add).BuildMenu(View + "#" + vidPath, out items);
      Assert.That(result.Ok, Is.True, result.ErrorCode + ": " + result.ErrorMessage);
      return items;
    }
    /// <summary>Пункты меню вместе с кнопками toolbar - одним списком.</summary>
    private static IEnumerable<MenuItemDto> Buttons(IEnumerable<MenuItemDto> items) {
      return items.SelectMany(i => i.Kind == MenuItemKind.Toolbar ? (IEnumerable<MenuItemDto>)i.Children : new[] { i });
    }

    private static string Vid(string path) {
      return View + "#" + path;
    }
    private JSC.JSObject Frame(string type, string vid) {
      return _sent.LastOrDefault(f => Text(f, "type") == type && Text(f, "vid") == vid);
    }
    private JSC.JSObject Added(string vid) {
      return Frame(ViewMessageTypes.EvntAdd, vid);
    }
    private JSC.JSObject Updated(string vid) {
      return Frame(ViewMessageTypes.EvntUpd, vid);
    }
    private static string Text(JSC.JSObject frame, string key) {
      JSC.JSValue v = frame[key];
      return v == null ? null : v.Value as string;
    }
    /// <summary>Поле-флаг кадра: отсутствующее поле - это выключено, как и явное false.</summary>
    private static bool Flag(JSC.JSObject frame, string key) {
      JSC.JSValue v = frame[key];
      return v != null && v.Defined && (bool)v;
    }
  }
}
