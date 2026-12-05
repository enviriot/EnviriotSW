///<remarks>This file is part of the <see cref="https://github.com/enviriot">Enviriot</see> project.<remarks>
using JSC = NiL.JS.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using X13.Repository;
using X13.WebUI.Helpers;

namespace X13.WebUI {
  // Builds the "Add block" context menu for an empty Logram canvas by walking the
  // /$YS/TYPES/LoBlock registry - the same data ES's palette panel reads
  // (ES/Logram/LogramForm.xaml.cs LoBlockLoad/LBDescrChanged), just rendered as a
  // categorized menu (one submenu per registry folder: Timer, Common, Math, ...)
  // instead of a flat drag-and-drop icon panel, since a menu with 20+ flat entries
  // is unusable. A descriptor topic (leaf, manifest.type=="Ext/LBDescr") becomes one
  // menu item; anything else is a category folder, recursed into and only added if
  // it actually yields at least one descriptor.
  internal static class LogramPaletteBuilder {
    private const string RegistryPath = "/$YS/TYPES/LoBlock";
    internal const string AddBlockCmdPrefix = "add-block:";

    internal static List<MenuItemDto> BuildAddMenu() {
      List<MenuItemDto> items = new List<MenuItemDto>();
      Topic registry = Topic.root.Get(RegistryPath, false);
      if(registry != null) AddCategory(registry, items);
      return items;
    }

    private static void AddCategory(Topic folder, List<MenuItemDto> items) {
      List<Topic> children = new List<Topic>(folder.children);
      children.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));
      foreach(Topic child in children) {
        if(IsDescriptor(child)) {
          MenuItemDto item = BuildBlockItem(child);
          if(item != null) items.Add(item);
          continue;
        }
        List<MenuItemDto> sub = new List<MenuItemDto>();
        AddCategory(child, sub);
        if(sub.Count > 0) {
          items.Add(new MenuItemDto() {
            Kind = MenuItemKind.Item,
            Text = child.name,
            Enabled = true,
            Willful = false,
            Children = sub,
          });
        }
      }
    }

    private static bool IsDescriptor(Topic topic) {
      return string.Equals(topic.GetField("type").AsString(null), "Ext/LBDescr", StringComparison.Ordinal);
    }

    // Tells a pin (right-click target inside a block, e.g. "En"/"Q" under a Timer
    // element) apart from a top-level element (block/variable, direct child of the
    // diagram) for BuildMenu's routing - true exactly when topic's own name is a
    // ddr'd Children entry of its PARENT's resolved type, i.e. the same test
    // LogramGraphController.BuildLayout uses to populate ElementLayout.Pins (mirrored
    // rather than shared, same reasoning as BuildAddPinItems above).
    internal static bool IsPin(Topic topic) {
      return PinDdr(topic) != 0;
    }

    // ddr pin-а по описанию типа его блока: < 0 - вход, > 0 - выход, 0 - не pin.
    private static int PinDdr(Topic topic) {
      if(topic?.parent == null) return 0;
      string typePath = topic.parent.GetField("type").AsString(null);
      Topic typeTopic = TypeHelper.ResolveTypeTopic(typePath);
      // JsLib.GetField, not the raw indexer: GetState() is `_state ?? JSValue.Null` and never
      // returns C# null, so the `?.` that used to sit here was dead and the index ran straight
      // into the JSValue.Undefined a grouping node under /$YS/TYPES carries - the same TypeError
      // already fixed in IconResource.ResolveTypeIcon. BuildMenu calls this, so it took the
      // whole element and pin context menu down, not one entry.
      JSC.JSValue children = typeTopic == null ? JSC.JSValue.NotExists : typeTopic.GetState().Field("Children");
      if(!children.IsObject()) return 0;
      return children[topic.name].AsInt("ddr", 0);
    }

    // Right-click on an existing block/variable element (not the empty canvas). Both start with
    // the common toolbar (Open, Show in Workspace, Copy path, Delete - no Trace: a block's own
    // state is never sent to the client, and a variable is traced from its pins, see
    // BuildVariablePinMenu). A genuine block then lists whichever declared pins aren't already
    // created on this instance yet (required pins are auto-created at block-creation time - see
    // LogramViewProvider.CreateRequiredChildren - so only optional ones normally show up here) -
    // flattened directly into the menu when there are few enough to fit without a submenu,
    // tucked under "Add pin" otherwise.
    internal static List<MenuItemDto> BuildElementMenu(Topic topic) {
      Topic typeTopic;
      JSC.JSValue pinSchema = PinSchema(topic, out typeTopic);
      bool canDelete = topic.parent != null && !topic.CheckAttribute(Topic.Attribute.Required);
      List<MenuItemDto> items = new List<MenuItemDto>() { Toolbar(topic, pinSchema != null ? "block" : "variable", false, canDelete) };
      if(pinSchema != null) {
        List<MenuItemDto> pinItems = BuildAddPinItems(topic, pinSchema, typeTopic);
        if(pinItems.Count >= 11) {
          items.Add(new MenuItemDto() { Kind = MenuItemKind.Item, Text = "Add pin", Enabled = true, Willful = false, Children = pinItems });
        } else {
          items.AddRange(pinItems);
        }
      }
      return items;
    }

    // Right-click on a block's pin - ports ES's loPin branch of LogramView.cs MenuItems. Only the
    // toolbar: Trace (mirrors t.SetField("Logram.trace", !ic) - toggled via
    // LogramViewProvider.ExecuteRpc's "trace" command, and drawn as ES draws it (LogramItems.cs):
    // the flag makes the pin's live value an on-canvas label, see logram-document.js #renderBlock
    // and LogramGraphController.SerializePinRow) next to the common items, and Disconnect on an
    // input - the one pin a wire ends at. Show in Workspace of an input reveals its source instead
    // when that is a variable of this diagram or a topic outside it (ExternalSource).
    internal static List<MenuItemDto> BuildPinMenu(Topic topic) {
      bool input = PinDdr(topic) < 0;
      MenuItemDto toolbar = Toolbar(topic, "pin", true, !topic.CheckAttribute(Topic.Attribute.Required), input);
      if(input) RevealSource(toolbar, ExternalSource(topic));
      return new List<MenuItemDto>() { toolbar };
    }

    // Точки переменной - её pin-ы: один топик с двумя якорями, поэтому Trace, Open, Copy path, Disconnect
    // и Delete относятся к самой переменной (клиент шлёт её vid с полем in/out). У входа есть Disconnect,
    // а Show in Workspace показывает любой источник Logram.bind. Нет источника - саму переменную.
    internal static List<MenuItemDto> BuildVariablePinMenu(Topic variable, bool input) {
      bool canDelete = variable.parent != null && !variable.CheckAttribute(Topic.Attribute.Required);
      MenuItemDto toolbar = Toolbar(variable, "variable", true, canDelete, input);
      if(input) RevealSource(toolbar, BoundSource(variable));
      return new List<MenuItemDto>() { toolbar };
    }

    // Источник Logram.bind, найденный так же, как его находит исполнитель (LoVariable.ManifestChanged - путь
    // от самого приёмника); null - связи нет или источник не существует.
    internal static Topic BoundSource(Topic sink) {
      string bind = sink == null ? null : sink.GetField("Logram.bind").AsString(null);
      Topic source;
      return !string.IsNullOrEmpty(bind) && sink.Exist(bind, out source) ? source : null;
    }

    // Источник входа блока, к которому ведёт Show in Workspace: переменная этой схемы или внешний топик.
    // Выход блока этой же схемы - null: он виден на схеме по проводу, и показывается сам вход.
    private static Topic ExternalSource(Topic sink) {
      Topic source = BoundSource(sink);
      if(source == null) return null;
      Topic diagram = sink.parent == null ? null : sink.parent.parent;
      return diagram != null && source.parent != null && source.parent.parent == diagram ? null : source;
    }

    private static void RevealSource(MenuItemDto toolbar, Topic source) {
      if(source == null) return;
      MenuBuilder.SetPath(toolbar.Children.Single(i => i.Cmd == ShowInWorkspaceCmd), source.path,
        "Reveal the bound source " + source.path + " in the Workspace tree");
    }

    internal const string VariableInput = "in";
    internal const string VariableOutput = "out";
    internal const string ShowInWorkspaceCmd = "show-in-workspace";
    internal const string UnbindCmd = "unbind";

    // Верхняя строка меню схемы - иконки, как toolbar дерева (MenuBuilder.BuildToolbar): Open, Show in
    // Workspace и Copy path выполняет клиент по пути vid, Trace, Disconnect и Delete - сервер (ExecuteRpc).
    // topic == null - строка параметра, топика которого ещё нет: путь уже известен, остальное недоступно.
    // disconnect - цель является концом провода (вход pin-а или переменной): кнопка снимает Logram.bind,
    // как Del для выделенного провода, и доступна, только пока связь есть.
    private static MenuItemDto Toolbar(Topic topic, string what, bool trace, bool canDelete, bool disconnect = false) {
      bool exists = topic != null;
      List<MenuItemDto> buttons = new List<MenuItemDto>() {
        ToolButton("open", "Open", "/ide/icons/cm_open.png", "Open " + what + " in Inspector", exists),
        ToolButton(ShowInWorkspaceCmd, "Show in Workspace", "/ide/icons/cm_workspace.svg", "Reveal " + what + " in the Workspace tree", exists),
        ToolButton(MenuBuilder.CopyPathCmd, "Copy path", "/ide/icons/cm_path.png", "Copy topic path", true),
      };
      if(trace) {
        MenuItemDto toggle = ToolButton("trace", "Trace", "/ide/icons/cm_trace.svg", "Show the value on the diagram (Logram.trace)", exists);
        toggle.Checked = exists && topic.GetField("Logram.trace").AsBool(false);
        buttons.Add(toggle);
      }
      if(disconnect) {
        buttons.Add(DisconnectButton(exists && !string.IsNullOrEmpty(topic.GetField("Logram.bind").AsString(null))));
      }
      buttons.Add(ToolButton("delete", "Delete", "/ide/icons/cm_delete.png", "Delete " + what, exists && canDelete));
      return new MenuItemDto() { Kind = MenuItemKind.Toolbar, Enabled = true, Willful = false, Children = buttons };
    }

    internal static MenuItemDto ToolButton(string cmd, string text, string icon, string hint, bool enabled) {
      return new MenuItemDto() { Kind = MenuItemKind.Item, Cmd = cmd, Text = text, Icon = icon, Hint = hint, Enabled = enabled, Willful = false };
    }

    // Disconnect одинаков во всех меню Logram и LogramPLC: подсказка не зависит ни от цели, ни от наличия связи -
    // неактивная кнопка и так видна, а "Not connected" путал там, где вход питает внешний Logram.bind.
    internal static MenuItemDto DisconnectButton(bool enabled) {
      return ToolButton(UnbindCmd, "Disconnect", "/ide/icons/cm_unbind.svg", "Disconnect the input", enabled);
    }

    internal static bool IsBlock(Topic topic) {
      Topic typeTopic;
      return PinSchema(topic, out typeTopic) != null;
    }

    internal const string EditParameterCmd = "edit-param";
    internal const string SetParameterCmd = "set-param";

    // Меню строки параметра (vid - путь дочернего топика, который может и отсутствовать): общий toolbar без
    // Trace и правка значения под ним. Boolean выбирается пунктами false/true, прочие виды вводятся текстом
    // в поле, которое клиент открывает по edit-param; разбирает текст сервер (LogramViewProvider, set-param).
    // Параметр, привязанный к переменной или внешнему топику, показывает в Workspace источник, как вход pin-а.
    internal static List<MenuItemDto> BuildParameterMenu(Topic block, LogramParameter parameter) {
      LogramParameterValue value = LogramParameters.Describe(block, parameter);
      bool canDelete = value.Topic != null && !value.Topic.CheckAttribute(Topic.Attribute.Required);
      MenuItemDto toolbar = Toolbar(value.Topic, "parameter", false, canDelete);
      RevealSource(toolbar, ExternalSource(value.Topic));
      List<MenuItemDto> items = new List<MenuItemDto>() { toolbar };
      if(value.Editable && value.Kind == LogramParameterKind.Boolean) {
        items.Add(ParameterItem(SetParameterCmd, parameter.Name, "false", "false", value.EditText == "false"));
        items.Add(ParameterItem(SetParameterCmd, parameter.Name, "true", "true", value.EditText == "true"));
      } else {
        MenuItemDto edit = ParameterItem(EditParameterCmd, parameter.Name, "Set value...", value.EditText, false);
        edit.Enabled = value.Editable;
        edit.Hint = value.Reason;
        items.Add(edit);
      }
      return items;
    }

    private static MenuItemDto ParameterItem(string cmd, string name, string text, string valueText, bool selected) {
      JSC.JSObject args = JSC.JSObject.CreateObject();
      args["name"] = name;
      args["text"] = valueText;
      return new MenuItemDto() { Kind = MenuItemKind.Item, Cmd = cmd, Text = text, Args = args, Enabled = true, Willful = false, Checked = selected };
    }

    // The element's own pin schema: its resolved type's Children when that declares at least
    // one ddr'd entry, null otherwise - which is precisely "this element is a block", the same
    // test LogramGraphController.ChildrenSchema makes (mirrored rather than shared, same
    // reasoning as IsPin above). Inside this file it is asked once per menu and handed on, so
    // the Trace gate and the Add-pin items can no longer disagree about what they are looking at.
    private static JSC.JSValue PinSchema(Topic topic, out Topic typeTopic) {
      typeTopic = TypeHelper.ResolveTypeTopic(topic.GetField("type").AsString(null));
      JSC.JSValue typeState = typeTopic?.GetState();
      if(!typeState.IsObject()) return null;
      JSC.JSValue children = typeState["Children"];
      if(!children.IsObject()) return null;
      foreach(var entry in children) {
        if(entry.Value.AsInt("ddr", 0) != 0) return children;
      }
      return null;
    }

    private static List<MenuItemDto> BuildAddPinItems(Topic topic, JSC.JSValue children, Topic typeTopic) {
      List<MenuItemDto> pins = new List<MenuItemDto>();
      foreach(var entry in children) {
        if(entry.Value.AsInt("ddr", 0) == 0) continue;
        if(topic.Get(entry.Key, false) != null) continue;
        pins.Add(MenuBuilder.BuildAddItem(entry.Key, entry.Value, typeTopic.path));
      }
      pins.Sort((a, b) => string.Compare(a.Text ?? a.Cmd, b.Text ?? b.Cmd, StringComparison.Ordinal));
      return pins;
    }

    // null for a descriptor with no usable state. IsDescriptor selects purely on the manifest
    // (type == "Ext/LBDescr"), so a topic can qualify while its state is still Undefined - and
    // indexing that threw, taking the entire /$YS/TYPES/LoBlock walk with it rather than one
    // entry. Skipped rather than listed: ExecuteAddBlock guards the same value and answers
    // logram_type_not_found, so the item could never have worked anyway.
    private static MenuItemDto BuildBlockItem(Topic descriptor) {
      JSC.JSValue state = descriptor.GetState();
      if(!state.IsObject()) return null;
      string typePath = TypeHelper.StripTypeRoot(descriptor.path);
      // ResolveIconRef, not ResolveIconValue: the latter only decodes data: URIs, and the
      // whole LoBlock/Variable category names its icons semantically ("Boolean", "Double",
      // "Integer", "String") the way the Core types do, so that section came through with no
      // icons at all. Unknown names still yield null - the Add/Action items deliberately send
      // an empty icon rather than falling back to ty_topic.png.
      string iconUrl = IconResource.ResolveIconRef(state.AsString("icon", null), typePath);
      return new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = AddBlockCmdPrefix + typePath,
        Text = descriptor.name,
        Icon = iconUrl,
        Hint = state.AsString("hint", null),
        Enabled = true,
        Willful = false,
      };
    }
  }
}
