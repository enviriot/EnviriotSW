///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System.Linq;
using NUnit.Framework;
using X13.Repository;

namespace X13.Tests {
  /// <summary>Общая схема манифеста: атрибуты и разделы ядра ставит Repo.Start, остальные разделы сливают плагины.</summary>
  [TestFixture]
  public class ManifestSchemaTests : RepoTestBase {
    /// <summary>Схема, которую PersistentStorage загружает после Repo.Start с DB прежних версий, теряет DB;
    /// разделы Repository и плагина сливаются с загруженными.</summary>
    [Test]
    public void Start_DropsDbFromTheSchemaLoadedAfterIt() {
      repo.Start();
      // Так PersistentStorage восстанавливает топик в своём Start: после Repo.Start и до первого тика.
      Topic stored = Topic.Declare(Topic.root, Repo.MANIFEST_SCHEMA);
      Topic.Fill(stored, JsLib.ParseJson("{\"mi\":{\"Old\":{}}}"), JsLib.ParseJson("{\"attr\":69}"), null);
      stored.PopulateState(JsLib.ParseJson("{\"mi\":{\"MQTT\":{\"default\":{}}}}"));
      Tick();

      using(Assert.EnterMultipleScope()) {
        Assert.That(stored.CheckAttribute(Topic.Attribute.DB), Is.False);
        Assert.That(stored.CheckAttribute(Topic.Attribute.Required | Topic.Attribute.Readonly | Topic.Attribute.Internal), Is.True);
        Assert.That(stored.GetState().Field("mi").Select(kv => kv.Key), Is.SupersetOf(new[] { "attr", "editor", "type", "MQTT" }));
      }
    }
  }
}