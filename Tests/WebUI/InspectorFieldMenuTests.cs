///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using X13.Repository;
using X13.WebUI;

namespace X13.Tests {
  /// <summary>Copy path строк State и манифеста в Inspector.</summary>
  [TestFixture]
  public class InspectorFieldMenuTests : RepoTestBase {
    /// <summary>Поле копируется полным путём: &lt;топик&gt;/+&lt;поле State&gt; и &lt;топик&gt;/#&lt;поле манифеста&gt;.</summary>
    /// <remarks>Корневая строка дерева - само значение: путь кончается маркером. У корня репозитория путь
    /// топика "/" не удваивает разделитель.</remarks>
    [Test]
    public void CopyPath_NamesTheFieldUnderItsTopic() {
      Topic topic = root.Get("/T1");
      topic.SetState(JsLib.ParseJson("{\"a\":{\"b\":1}}"));
      topic.SetField("x.y", Num(1));
      Tick();
      using(var state = new StateTreeController(_ => { }, new ViewTargetRegistry(), topic, "inspstate"))
      using(var manifest = new ManifestTreeController(_ => { }, new ViewTargetRegistry(), topic, "inspmanifest"))
      using(var rootState = new StateTreeController(_ => { }, new ViewTargetRegistry(), root, "inspstate")) {
        Assert.That(CopyPath(state.BuildMenu, "inspstate#/T1#a.b"), Is.EqualTo("/T1/+a.b"));
        Assert.That(CopyPath(state.BuildMenu, "inspstate#/T1"), Is.EqualTo("/T1/+"));
        Assert.That(CopyPath(manifest.BuildMenu, "inspmanifest#/T1#x.y"), Is.EqualTo("/T1/#x.y"));
        Assert.That(CopyPath(rootState.BuildMenu, "inspstate#/#a"), Is.EqualTo("/+a"));
      }
    }

    private delegate ViewOpResult MenuBuilderCall(string vid, out List<MenuItemDto> items);

    private static string CopyPath(MenuBuilderCall build, string vid) {
      List<MenuItemDto> items;
      ViewOpResult result = build(vid, out items);
      Assert.That(result.Ok, Is.True, result.ErrorCode + ": " + result.ErrorMessage);
      return items.Single(i => i.Cmd == "copy-path").Args.AsString("path", null);
    }
  }
}
