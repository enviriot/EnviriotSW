using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using X13.Periphery;
using X13.Plc;
using X13.WebUI;
using JSC = NiL.JS.Core;

namespace X13.Tests {
  [TestFixture]
  public class NodeAvailabilityTests : RepoTestBase {
    private sealed class Gate : IMsGate {
      public readonly List<MsMessage> Sent = new List<MsMessage>();
      public byte gwIdx { get { return 1; } }
      public byte gwRadius { get { return 1; } }
      public string name { get { return "fixture"; } }
      public string Addr2If(byte[] addr) { return "fixture"; }
      public void SendGw(byte[] addr, MsMessage msg) { Sent.Add(msg); }
      public void SendGw(MsDevice dev, MsMessage msg) { Sent.Add(msg); }
      public void Tick() { }
      public void Stop() { }
    }
    private static MsPublish Report(ushort id, byte[] data, ushort message = 1, bool duplicate = false) {
      var bytes = new byte[7 + data.Length];
      bytes[0] = (byte)bytes.Length; bytes[1] = 0x0C; bytes[2] = (byte)(0x31 | (duplicate ? 0x80 : 0));
      bytes[3] = (byte)(id >> 8); bytes[4] = (byte)id; bytes[5] = (byte)(message >> 8); bytes[6] = (byte)message;
      Array.Copy(data, 0, bytes, 7, data.Length);
      return new MsPublish(bytes, 0, bytes.Length);
    }
    [Test]
    public void ReportsAreAcknowledgedUnsignedAndNeverEchoed() {
      var node = root.Get("/dev/availability", true);
      var gate = new Gate();
      var device = new MsDevice(new MQTT_SNPl(), node) { _gate = gate, State = State.Connected };
      Tick(); gate.Sent.Clear();
      try {
        byte[] mask = { 53, 240, 239, 14, 255 };
        device.ProcessInPacket(Report(0xFFD8, mask));
        device.ProcessInPacket(Report(0xFFD9, new byte[] { 254 }, 2));
        Tick();
        Assert.That(PlcCapabilities.ReadPins(node.GetField(PlcCapabilities.PinsField)), Is.EqualTo(mask));
        Assert.That(node.GetField(PlcCapabilities.UartsField).AsInt(-1), Is.EqualTo(254));
        Assert.That(node.GetField("mi").Defined, Is.False, "the report is described by the shared manifest schema, not by the device");
        Assert.That(gate.Sent.OfType<MsPubAck>().Select(a => a.retCode), Is.EqualTo(new[] { MsReturnCode.Accepted, MsReturnCode.Accepted }));
        Assert.That(gate.Sent.OfType<MsPublish>(), Is.Empty);
        Assert.That(node.children, Is.Empty);
        device.ProcessInPacket(Report(0xFFD8, new byte[4], 3));
        device.ProcessInPacket(Report(0xFFD9, new byte[2], 4));
        Tick();
        Assert.That(PlcCapabilities.ReadPins(node.GetField(PlcCapabilities.PinsField)), Is.EqualTo(mask));
        Assert.That(node.GetField(PlcCapabilities.UartsField).AsInt(-1), Is.EqualTo(254));
        Assert.That(gate.Sent.OfType<MsPubAck>().Last().retCode, Is.EqualTo(MsReturnCode.InvalidTopicId));
        device.ProcessInPacket(Report(0xFFD8, new byte[5], 5));
        Tick();
        Assert.That(PlcCapabilities.ReadPins(node.GetField(PlcCapabilities.PinsField)), Is.EqualTo(new byte[5]));
        device.ProcessInPacket(Report(0xFFD8, mask, 5, true));
        Tick();
        Assert.That(PlcCapabilities.ReadPins(node.GetField(PlcCapabilities.PinsField)), Is.EqualTo(new byte[5]), "duplicate is acknowledged without applying it again");
        var connect = new byte[] { 7, 4, 4, 1, 0, 30, 65 };
        device.Connect(new MsConnect(connect, 0, connect.Length));
        device.ProcessInPacket(Report(0xFFD8, mask, 5, true));
        Tick();
        Assert.That(PlcCapabilities.ReadPins(node.GetField(PlcCapabilities.PinsField)), Is.EqualTo(mask), "reconnect starts a new receive history");
        Assert.That(root.Get("/dev/other", true).GetField(PlcCapabilities.PinsField).Defined, Is.False);
      } finally { device.Stop(); }
    }

    /// <summary>Модель и отчёты устройства в Inspector только для чтения и не удаляются; обычное поле MQTT-SN правится.</summary>
    /// <remarks>Защита от случайного нажатия задана данными - attr 3 в разделе MQTT-SN общей схемы манифеста.</remarks>
    [Test]
    public void Reports_AreReadOnlyInTheManifestPane() {
      MQTT_SNPl.DeclareManifestSchema();
      var node = root.Get("/dev/reports", true);
      node.SetField(MQTT_SNPl.FLD_MODEL, "E1S10.400");
      node.SetField(PlcCapabilities.PinsField, new ByteArray(new byte[5]));
      node.SetField(PlcCapabilities.UartsField, 1);
      node.SetField("MQTT-SN.SupressInputs", new ByteArray(new byte[1]));
      node.SetField("MQTT-SN.SleepTime", 10);
      Tick();
      var sent = new List<JSC.JSObject>();
      using(var manifest = new ManifestTreeController(sent.Add, new ViewTargetRegistry(), node, "inspmanifest")) {
        manifest.Expand("inspmanifest#/dev/reports#MQTT-SN", true);
        using(Assert.EnterMultipleScope()) {
          foreach(string field in new[] { "model", "AvailablePins", "AvailableUarts", "SupressInputs" }) {
            string vid = "inspmanifest#/dev/reports#MQTT-SN." + field;
            Assert.That(Row(sent, vid).AsBool("readonly", false), Is.True, field);
            Assert.That(DeleteEnabled(manifest, vid), Is.False, field);
          }
          Assert.That(Row(sent, "inspmanifest#/dev/reports#MQTT-SN.SleepTime").AsBool("readonly", false), Is.False);
          Assert.That(DeleteEnabled(manifest, "inspmanifest#/dev/reports#MQTT-SN.SleepTime"), Is.True);
          Assert.That(ManifestRpcDispatcher.Execute(node, PlcCapabilities.PinsField, "delete", null).ErrorCode, Is.EqualTo("delete_target_required"));
        }
      }
    }

    private static JSC.JSObject Row(List<JSC.JSObject> sent, string vid) {
      return sent.Last(r => r.AsString("vid", null) == vid);
    }

    private static bool DeleteEnabled(ManifestTreeController manifest, string vid) {
      List<MenuItemDto> items;
      Assert.That(manifest.BuildMenu(vid, out items).Ok, Is.True, vid);
      return items.Single(i => i.Cmd == "delete").Enabled;
    }
    [Test]
    public void ScannerRecordsUseExistingInfoReceivePath() {
      var node = root.Get("/dev/log-stream", true);
      var device = new MsDevice(new MQTT_SNPl(), node) { _gate = new Gate(), State = State.Connected };
      using(var received = new ManualResetEventSlim()) {
        Action<LogLevel, DateTime, string> handler = (level, time, text) => {
          if(level == LogLevel.Info && text.Contains("TWI0 addr=118")) received.Set();
        };
        Log.Write += handler;
        try {
          device.ProcessInPacket(Report(0xFFE1, Encoding.ASCII.GetBytes("TWI0 addr=118")));
          Assert.That(received.Wait(3000), Is.True);
        } finally { Log.Write -= handler; device.Stop(); }
      }
    }
  }
}
