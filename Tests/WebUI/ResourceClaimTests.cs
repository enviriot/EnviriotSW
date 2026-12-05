///<remarks>Этот файл является частью проекта <see cref="https://github.com/enviriot">Enviriot</see>.<remarks>
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using X13.Repository;
using X13.WebUI;
using JSC = NiL.JS.Core;

namespace X13.Tests {
  /// <summary>Учёт заявок rc в меню Add: из какого шаблона Children создан каждый ребёнок.</summary>
  /// <remarks>Шаблоны - по образцу опубликованного описания A1S10: ключ шаблона и тег ребёнка различаются
  /// (Ai00 даёт тег Ai0).</remarks>
  [TestFixture]
  public class ResourceClaimTests : RepoTestBase {
    private Topic _dev;

    [SetUp]
    public void SetUpDevice() {
      root.Get(Repo.MANIFEST_SCHEMA).PopulateState(Json("{'mi':{'MQTT-SN':{'attr':1,'mi':{'tag':{'attr':3,'identity':true}}}}}"));
      root.Get("/$YS/TYPES/MQTT-SN/T").SetState(Json("{'Children':{"
        + "'Ai00':{'default':0,'manifest':{'MQTT-SN':{'tag':'Ai0'}},'rc':'X9,X10'},"
        + "'Ip00':{'default':false,'manifest':{'MQTT-SN':{'tag':'Ip0'}},'rc':'X9'},"
        + "'In10':{'default':false,'manifest':{'MQTT-SN':{'tag':'In10'}},'rc':'X21'},"
        + "'Op10':{'default':false,'manifest':{'MQTT-SN':{'tag':'Op10'}},'rc':'X21'},"
        + "'Sa':{'default':0,'manifest':{'MQTT-SN':{'tag':'---'}},'rc':'X30'},"
        + "'Sb':{'default':0,'manifest':{'MQTT-SN':{'tag':'---'}},'rc':'X31'},"
        + "'Sc':{'default':0,'manifest':{'MQTT-SN':{'tag':'---'}},'rc':'X30'}}}"));
      _dev = root.Get("/dev/d");
      _dev.SetField("type", Str("MQTT-SN/T"));
      Tick();
    }

    /// <summary>Ребёнок из Add назван ключом шаблона, а тег у него свой - шаблон находится по тегу.</summary>
    [Test]
    public void ChildAddedFromTemplate_ClaimsItsResources() {
      Child("Ai00", "Ai0");
      using(Assert.EnterMultipleScope()) {
        Assert.That(Offered(), Does.Not.Contain("Ip00"));
        Assert.That(Offered(), Does.Contain("In10"));
        Assert.That(Add("Ip00").ErrorCode, Is.EqualTo("add_resource_busy"));
      }
    }

    /// <summary>Устройство само создаёт детей с именем по тегу; шаблон находится по тому же тегу.</summary>
    [Test]
    public void ChildCreatedByTheDevice_ClaimsItsResources() {
      Child("Ai0", "Ai0");
      Assert.That(Offered(), Does.Not.Contain("Ip00"));
    }

    /// <summary>Без тега шаблон ищется по имени ребёнка.</summary>
    [Test]
    public void UntaggedChild_IsMatchedByName() {
      Child("In10", null);
      Assert.That(Offered(), Does.Not.Contain("Op10"));
    }

    /// <summary>Тег, совпавший с несколькими шаблонами, ребёнка не опознаёт - шаблон ищется по имени.</summary>
    [Test]
    public void TagSharedByTemplates_FallsBackToTheName() {
      Child("Sa", "---");
      using(Assert.EnterMultipleScope()) {
        Assert.That(Offered(), Does.Not.Contain("Sc"));
        Assert.That(Offered(), Does.Contain("Sb"));
      }
    }

    private void Child(string name, string tag) {
      Topic child = _dev.Get(name);
      if(tag != null) child.SetField("MQTT-SN.tag", Str(tag));
      Tick();
    }

    /// <summary>Ключи пунктов Add меню устройства, включая вложенные подменю.</summary>
    private List<string> Offered() {
      var keys = new List<string>();
      Collect(MenuBuilder.Build(_dev), keys);
      return keys;
    }

    private static void Collect(IEnumerable<MenuItemDto> items, List<string> keys) {
      foreach(MenuItemDto item in items) {
        if(item.Cmd != null && item.Cmd.StartsWith("add:")) keys.Add(item.Cmd.Substring(4));
        if(item.Children != null) Collect(item.Children, keys);
      }
    }

    private ViewOpResult Add(string key) {
      return TopicRpcDispatcher.Execute(_dev, "add:" + key, JSC.JSValue.Undefined);
    }

    private static JSC.JSValue Json(string text) {
      return JsLib.ParseJson(text.Replace('\'', '"'));
    }
  }
}
