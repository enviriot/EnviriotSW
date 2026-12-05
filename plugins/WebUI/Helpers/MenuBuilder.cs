///<remarks>This file is part of the <see cref="https://github.com/enviriot">Enviriot</see> project.<remarks>
using NiL.JS.Extensions;
using JSC = NiL.JS.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using X13.Repository;
using X13.WebUI.Helpers;

namespace X13.WebUI {
  internal static class MenuBuilder {
    internal static List<MenuItemDto> Build(Topic topic) {
      List<MenuItemDto> items = new List<MenuItemDto>();
      items.Add(BuildToolbar(topic));
      AddAddMenuItems(topic, items);
      AddActionMenuItems(topic, items);
      AddRootCatalogMenuItem(topic, items);
      AddRootImportMenuItem(topic, items);
      AddChartMenuItem(topic, items);
      AddExportMenuItem(topic, items);
      return items;
    }

    private static MenuItemDto BuildToolbar(Topic topic) {
      bool canOpen = topic != null;
      bool isNormalTopic = topic != null && topic.parent != null;
      bool canModify = isNormalTopic && !topic.CheckAttribute(Topic.Attribute.Required);
      return new MenuItemDto() {
        Kind = MenuItemKind.Toolbar,
        Enabled = true,
        Willful = false,
        Children = new List<MenuItemDto>() {
          MenuItem("open", "Open", "/ide/icons/cm_open.png", "Open topic", canOpen),
          MenuItem("open-tab", "Open in new tab", "/ide/icons/cm_doc.png", "Open topic in new tab", canOpen),
          MenuItem("copy-path", "Copy path", "/ide/icons/cm_path.png", "Copy topic path", canOpen),
          MenuItem("rename", "Rename", "/ide/icons/cm_rename.png", "Rename topic", canModify),
          MenuItem("cut", "Cut", "/ide/icons/cm_cut.png", "Cut topic", canModify),
          MenuItem("paste", "Paste", "/ide/icons/cm_paste.png", "Paste topic", false),
          MenuItem("delete", "Delete", "/ide/icons/cm_delete.png", "Delete topic", canModify),
        },
      };
    }

    internal const string CopyPathCmd = "copy-path";

    // Полный путь поля для Copy path: "<путь топика>/+<путь в State>" и "<путь топика>/#<путь в манифесте>".
    // Имя топика не может быть ни "+", ни "#" (Topic.IsValidName), так что сегмент-маркер с топиком не спутать.
    internal static string StatePath(string topicPath, string fieldPath) {
      return FieldAddress(topicPath, '+', fieldPath);
    }

    internal static string ManifestPath(string topicPath, string fieldPath) {
      return FieldAddress(topicPath, '#', fieldPath);
    }

    private static string FieldAddress(string topicPath, char marker, string fieldPath) {
      string topic = string.IsNullOrEmpty(topicPath) || topicPath == "/" ? string.Empty : topicPath;
      return topic + "/" + marker + (fieldPath ?? string.Empty);
    }

    // Кнопка или пункт меню несёт свою цель в args.path: клиент берёт её вместо пути топика из vid.
    internal static void SetPath(MenuItemDto item, string path, string hint) {
      JSC.JSObject args = JSC.JSObject.CreateObject();
      args["path"] = path;
      item.Args = args;
      if(hint != null) item.Hint = hint;
    }

    // Copy path строки State/манифеста в Inspector: путь поля, а не топика.
    internal static MenuItemDto CopyFieldPathItem(string path) {
      MenuItemDto item = MenuItem(CopyPathCmd, "Copy path", "/ide/icons/cm_path.png", null, true);
      SetPath(item, path, "Copy " + path);
      return item;
    }

    private static MenuItemDto MenuItem(string cmd, string text, string icon, string hint, bool enabled) {
      return new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = cmd,
        Text = text,
        Icon = icon,
        Hint = hint,
        Enabled = enabled,
        Willful = false,
      };
    }

    private static void AddRootCatalogMenuItem(Topic topic, List<MenuItemDto> items) {
      if(topic == null || topic.parent != null) return;
      items.Add(new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = "catalog",
        Text = "Catalog",
        Icon = "/ide/icons/cm_catalog.png",
        Hint = "Open catalog",
        Enabled = true,
        Willful = false,
      });
    }

    private static void AddRootImportMenuItem(Topic topic, List<MenuItemDto> items) {
      if(topic == null || topic.parent != null) return;
      items.Add(new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = "import",
        Text = "Import",
        Icon = "/ide/icons/cm_import.png",
        Hint = "Import .xst file",
        Enabled = true,
        Willful = false,
      });
      items.Add(new MenuItemDto() { Kind = MenuItemKind.Separator, Enabled = true });
    }

    private static void AddExportMenuItem(Topic topic, List<MenuItemDto> items) {
      if(topic == null) return;
      items.Add(new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = "export",
        Text = "Export",
        Icon = "/ide/icons/cm_export.png",
        Hint = "Export topic to .xst file",
        Enabled = true,
        Willful = false,
      });
    }

    /// <summary>"Chart" - the topic's archived history, for topics the archivist actually keeps.</summary>
    /// <remarks>Offered from the menu regardless of what the row's AltView says, and that is the
    /// point of the two being separate: AltView names the ONE view a breadcrumb button can
    /// offer, and Logram wins it, so a Logram topic that is also archived would otherwise have
    /// no route to its chart at all. The menu is built server-side, one topic at a time, with
    /// the field already in hand - see RowProjector.IsArchived for how it is read.</remarks>
    private static void AddChartMenuItem(Topic topic, List<MenuItemDto> items) {
      if(!RowProjector.IsArchived(topic)) return;
      items.Add(new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = "chart",
        Text = "Chart",
        Icon = "/ide/icons/cm_chart.svg",
        Hint = "Show archived history",
        Enabled = true,
        Willful = false,
      });
    }

    private static void AddActionMenuItems(Topic topic, List<MenuItemDto> items) {
      if(topic == null) return;

      List<MenuItemDto> actionItems = ResolveActionItems(topic);
      if(actionItems.Count == 0) return;

      if(actionItems.Count < 4) {
        items.AddRange(actionItems);
      } else {
        items.Add(new MenuItemDto() {
          Kind = MenuItemKind.Item,
          Text = "Action",
          Enabled = true,
          Willful = false,
          Children = actionItems,
        });
      }
      items.Add(new MenuItemDto() { Kind = MenuItemKind.Separator, Enabled = true });
    }

    private static List<MenuItemDto> ResolveActionItems(Topic topic) {
      return ResolveActions(topic)
        .Select(a => {
          string text = a.Descriptor.AsString("text", null);
          return new MenuItemDto() {
            Kind = MenuItemKind.Item,
            Cmd = "action:" + a.Name,
            Text = string.IsNullOrWhiteSpace(text) ? a.Name : text,
            Icon = ResolveMenuIcon(a.Descriptor.AsString("icon", null), a.Name, a.SourcePath),
            Hint = a.Descriptor.AsString("hint", null),
            Enabled = true,
            Willful = false,
          };
        })
        .OrderBy(z => z.Text ?? z.Cmd, StringComparer.Ordinal)
        .ToList();
    }

    internal static bool ResolveActionDescriptor(Topic topic, string name, out JSC.JSValue descriptor) {
      ActionEntry entry = ResolveActions(topic).Find(a => a.Name == name);
      descriptor = entry == null ? null : entry.Descriptor;
      return entry != null;
    }

    /// <summary>Действие, объявленное топиком или его типом.</summary>
    internal sealed class ActionEntry {
      public string Name;
      public JSC.JSValue Descriptor;
      /// <summary>Топик, объявивший действие: от него зависит имя иконки из data:image.</summary>
      public string SourcePath;
    }

    /// <summary>Действия топика в порядке объявления: сначала собственные, затем типа.</summary>
    /// <remarks>Совпавшее имя берётся один раз, собственная запись перекрывает запись типа. Меню сортирует
    /// пункты по подписи, а кнопки (ActionButtons) идут в порядке объявления.</remarks>
    internal static List<ActionEntry> ResolveActions(Topic topic) {
      List<ActionEntry> result = new List<ActionEntry>();
      if(topic == null) return result;
      HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
      AddActions(topic.GetField("Action"), topic.path, result, seen);

      Topic typeTopic = ResolveTopicType(topic);
      if(typeTopic != null) {
        JSC.JSValue typeState = typeTopic.GetState();
        if(typeState.IsObject()) AddActions(typeState["Action"], typeTopic.path, result, seen);
      }
      return result;
    }

    private static void AddActions(JSC.JSValue actions, string sourcePath, List<ActionEntry> result, HashSet<string> seen) {
      if(!actions.IsObject()) return;
      foreach(var kv in actions) {
        JSC.JSValue action = kv.Value;
        if(!action.IsObject()) continue;
        string name = action.AsString("name", null);
        if(string.IsNullOrWhiteSpace(name)) name = kv.Key;
        if(string.IsNullOrWhiteSpace(name) || !seen.Add(name)) continue;
        result.Add(new ActionEntry() { Name = name, Descriptor = action, SourcePath = sourcePath });
      }
    }

    private static void AddAddMenuItems(Topic topic, List<MenuItemDto> items) {
      if(topic == null) return;

      Dictionary<string, AddActionEntry> actions = ResolveAddActions(topic);
      if(actions == null || actions.Count == 0) return;

      List<MenuItemDto> addItems = new List<MenuItemDto>();
      foreach(KeyValuePair<string, AddActionEntry> action in actions.OrderBy(z => z.Key, StringComparer.Ordinal)) {
        if(ResourceBusy(topic, actions, action.Key, action.Value.Action)) continue;
        addItems.Add(BuildAddItem(action.Key, action.Value.Action, action.Value.SourcePath, action.Value.Menu));
      }
      if(addItems.Count == 0) return;

      bool hasGroups = addItems.Any(z => !string.IsNullOrEmpty(z.Hint) && z.Hint.StartsWith("menu:", StringComparison.Ordinal));
      if(addItems.Count < 8 && !hasGroups) {
        items.AddRange(addItems);
      } else {
        MenuItemDto addRoot = new MenuItemDto() {
          Kind = MenuItemKind.Item,
          Text = "Add",
          Enabled = true,
          Willful = false,
          Children = new List<MenuItemDto>(),
        };
        foreach(MenuItemDto item in addItems) {
          string menu = null;
          if(!string.IsNullOrEmpty(item.Hint) && item.Hint.StartsWith("menu:", StringComparison.Ordinal)) {
            menu = item.Hint.Substring(5);
            item.Hint = actions[item.Text].Action.AsString("hint", null);
          }
          AddToMenuTree(addRoot.Children, menu, item);
        }
        items.Add(addRoot);
      }
      items.Add(new MenuItemDto() { Kind = MenuItemKind.Separator, Enabled = true });
    }

    // Tracks, alongside each add-action's manifest value, the path of the topic
    // that actually declared it (the current topic for its own inline "Children"
    // field, or the type/Core topic when the action is inherited) - needed so
    // dynamic (inline data:image) icons resolve under the declaring topic's path,
    // not the instance topic being right-clicked.
    internal sealed class AddActionEntry {
      public JSC.JSValue Action;
      public string SourcePath;
      // Submenu given by the catalog folder the action sits in (Math for
      // /$YS/TYPES/LPLC/Math/ADD under "Children":"/$YS/TYPES/LPLC"); null - none.
      public string Menu;
    }

    internal static Dictionary<string, AddActionEntry> ResolveAddActions(Topic topic) {
      Dictionary<string, AddActionEntry> actions = new Dictionary<string, AddActionEntry>(StringComparer.Ordinal);
      JSC.JSValue ownChildren = topic == null ? null : topic.GetField("Children");
      Topic typeTopic = ResolveTopicType(topic);
      JSC.JSValue typeChildren = TypeChildrenValue(typeTopic);

      if(ownChildren.IsObject()) {
        AddActionsFromObject(ownChildren, actions, topic.path);
        if(typeChildren.IsObject()) AddActionsFromObject(typeChildren, actions, typeTopic.path);
      } else if(ownChildren.Is<string>()) {
        AddActionsFromChildrenPath(ownChildren, actions);
      } else if(typeChildren.IsObject()) {
        AddActionsFromObject(typeChildren, actions, typeTopic.path);
      } else if(typeChildren.Is<string>()) {
        AddActionsFromChildrenPath(typeChildren, actions);
      }

      if(actions.Count == 0) AddActionsFromTopicChildren(Topic.root.Get("/$YS/TYPES/Core", false), actions);
      return actions;
    }

    private static JSC.JSValue TypeChildrenValue(Topic typeTopic) {
      if(typeTopic == null) return JSC.JSValue.NotExists;
      JSC.JSValue state = typeTopic.GetState();
      if(!state.IsObject()) return JSC.JSValue.NotExists;
      return state["Children"];
    }

    /// <summary>Запись ребёнка с этим именем в Children родителя: из собственного манифеста, затем из State типа.</summary>
    /// <remarks>Только объектная форма Children: строковый путь называет каталог шаблонов Add, а не детей.
    /// Запись не обязана быть шаблоном Add: без default и manifest она пункта Add не даёт и лишь описывает
    /// существующего ребёнка - например, multiline у src программы pa0.</remarks>
    internal static JSC.JSValue ChildEntry(Topic parent, string name) {
      if(parent == null || string.IsNullOrEmpty(name)) return JSC.JSValue.NotExists;
      JSC.JSValue own = parent.GetField("Children");
      if(own.IsObject() && own[name].IsObject()) return own[name];
      JSC.JSValue type = TypeChildrenValue(ResolveTopicType(parent));
      if(type.IsObject() && type[name].IsObject()) return type[name];
      return JSC.JSValue.NotExists;
    }

    private static Topic ResolveTopicType(Topic topic) {
      if(topic == null) return null;
      string typePath = topic.GetField("type").AsString(null);
      return TypeHelper.ResolveTypeTopic(typePath);
    }

    private static void AddActionsFromChildrenPath(JSC.JSValue children, Dictionary<string, AddActionEntry> actions) {
      string sourcePath = children.AsString(null);
      if(string.IsNullOrWhiteSpace(sourcePath)) return;
      AddActionsFromTopicChildren(Topic.root.Get(sourcePath, false), actions);
    }

    private static void AddActionsFromObject(JSC.JSValue obj, Dictionary<string, AddActionEntry> actions, string sourcePath) {
      if(!obj.IsObject()) return;
      foreach(var kv in obj) {
        if(actions.ContainsKey(kv.Key)) continue;
        if(IsAddAction(kv.Value)) actions.Add(kv.Key, new AddActionEntry() { Action = kv.Value, SourcePath = sourcePath });
      }
      if(obj.__proto__.IsObject()) {
        AddActionsFromObject(obj.__proto__, actions, sourcePath);
      }
    }

    // A child that is no action itself is a group folder of the catalog: its actions
    // go into a submenu named after it, so a catalog can be grouped the way
    // /$YS/TYPES/LoBlock is, without each type repeating its group in "menu".
    private static void AddActionsFromTopicChildren(Topic source, Dictionary<string, AddActionEntry> actions, string group = null) {
      if(source == null) return;
      foreach(Topic child in source.children) {
        if(child == null || child.disposed) continue;
        JSC.JSValue state = child.GetState();
        if(!IsAddAction(state)) {
          AddActionsFromTopicChildren(child, actions, group == null ? child.name : group + "/" + child.name);
        } else if(!actions.ContainsKey(child.name)) {
          actions.Add(child.name, new AddActionEntry() { Action = state, SourcePath = source.path, Menu = group });
        }
      }
    }

    private static bool IsAddAction(JSC.JSValue action) {
      if(!action.IsObject()) return false;
      return action["default"].Defined || action["manifest"].Defined;
    }

    // internal: also built directly by LogramPaletteBuilder for a Logram block's
    // "Add pin" submenu, which walks the type's Children/pin schema itself (filtered
    // to real ddr'd pins not already present) rather than going through
    // ResolveAddActions - that method's Core-fallback (for typeless topics) doesn't
    // make sense on a Logram canvas element, so it deliberately isn't reused here.
    internal static MenuItemDto BuildAddItem(string key, JSC.JSValue action, string sourcePath, string group = null) {
      string menu = action.AsString("menu", null);
      if(group != null) menu = string.IsNullOrWhiteSpace(menu) ? group : group + "/" + menu;
      string hint = action.AsString("hint", null);
      MenuItemDto item = new MenuItemDto() {
        Kind = MenuItemKind.Item,
        Cmd = "add:" + key,
        Text = key,
        Icon = ResolveMenuIcon(action.AsString("icon", null), key, sourcePath),
        Hint = string.IsNullOrWhiteSpace(menu) ? hint : ("menu:" + menu),
        Enabled = true,
        Willful = action.AsBool("willful", false),
      };
      return item;
    }

    private static void AddToMenuTree(List<MenuItemDto> root, string menu, MenuItemDto item) {
      if(string.IsNullOrWhiteSpace(menu)) {
        root.Add(item);
        return;
      }
      List<MenuItemDto> current = root;
      foreach(string part in menu.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) {
        MenuItemDto node = current.FirstOrDefault(z => z.Kind == MenuItemKind.Item && z.Cmd == null && z.Text == part);
        if(node == null) {
          node = new MenuItemDto() {
            Kind = MenuItemKind.Item,
            Text = part,
            Enabled = true,
            Willful = false,
            Children = new List<MenuItemDto>(),
          };
          current.Add(node);
        }
        if(node.Children == null) node.Children = new List<MenuItemDto>();
        current = node.Children;
      }
      current.Add(item);
    }

    internal static bool ResourceBusy(Topic topic, Dictionary<string, AddActionEntry> actions, string key, JSC.JSValue action) {
      string rc = action.AsString("rc", null);
      if(string.IsNullOrWhiteSpace(rc)) return false;
      List<RcUse> used = BuildUsedResources(topic, actions);
      foreach(string cur in rc.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) {
        string trimmed = cur.Trim();
        int pos;
        if(trimmed.Length <= 1 || !int.TryParse(trimmed.Substring(1), out pos)) continue;
        if(pos < used.Count && ((trimmed[0] == (char)RcUse.Exclusive && used[pos] != RcUse.None) || (trimmed[0] == (char)RcUse.Shared && used[pos] != RcUse.None && used[pos] != RcUse.Shared))) return true;
      }
      return false;
    }

    private static List<RcUse> BuildUsedResources(Topic topic, Dictionary<string, AddActionEntry> actions) {
      List<RcUse> used = new List<RcUse>();
      if(topic == null) return used;
      List<string> identity = IdentityFields();
      foreach(Topic child in topic.children) {
        AddActionEntry entry = TemplateOf(child, actions, identity);
        if(entry == null) continue;
        JSC.JSValue action = entry.Action;
        string rc = action.AsString("rc", null);
        if(string.IsNullOrWhiteSpace(rc)) continue;
        foreach(string cur in rc.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) {
          string trimmed = cur.Trim();
          int pos;
          if(trimmed.Length <= 1 || !int.TryParse(trimmed.Substring(1), out pos)) continue;
          while(pos >= used.Count) used.Add(RcUse.None);
          // A Shared claim registers only on a free slot: it must be recorded (so a later
          // Exclusive request sees the slot taken) but must never overwrite a stronger claim
          // already there. The test used to read "!= RcUse.None", which inverted both halves -
          // the first S on a free slot went unrecorded, letting an X double-allocate it, and an
          // S landing on an X quietly downgraded the Exclusive. Live on MQTT-SN device types:
          // S4M13's PWM channels share timer S40 while its counters demand X40.
          if(trimmed[0] != (char)RcUse.None && (trimmed[0] != (char)RcUse.Shared || used[pos] == RcUse.None)) used[pos] = (RcUse)trimmed[0];
        }
      }
      return used;
    }

    /// <summary>Шаблон Children, из которого создан ребёнок, или null.</summary>
    /// <remarks>Имя ребёнка ненадёжно: топик могли переименовать, а устройство само создаёт детей с именем по
    /// тегу (Ai0), тогда как Add называет их ключом шаблона (Ai00). Поэтому сначала ищется шаблон, у которого
    /// в manifest то же значение поля-идентификатора, что у ребёнка. Значение, совпавшее с несколькими шаблонами
    /// (например, тег "---" у служебных детей), ребёнка не опознаёт - тогда шаблон ищется по имени.</remarks>
    internal static AddActionEntry TemplateOf(Topic child, Dictionary<string, AddActionEntry> actions, IList<string> identity) {
      if(child == null || actions == null) return null;
      if(identity != null) {
        foreach(string path in identity) {
          JSC.JSValue value = child.GetField(path);
          if(value.IsNullOrUndefined()) continue;
          AddActionEntry found = null;
          bool ambiguous = false;
          foreach(AddActionEntry entry in actions.Values) {
            if(!JsLib.SameValue(entry.Action.Field("manifest").Field(path), value)) continue;
            if(found != null) {
              ambiguous = true;
              break;
            }
            found = entry;
          }
          if(found != null && !ambiguous) return found;
        }
      }
      AddActionEntry byName;
      return actions.TryGetValue(child.name, out byName) ? byName : null;
    }

    /// <summary>Пути полей манифеста, помеченных в общей схеме признаком identity.</summary>
    internal static List<string> IdentityFields() {
      List<string> paths = new List<string>();
      Topic schema = Topic.root.Get(Repo.MANIFEST_SCHEMA, false);
      if(schema != null) CollectIdentityFields(schema.GetState().Field("mi"), null, paths);
      return paths;
    }

    private static void CollectIdentityFields(JSC.JSValue catalog, string prefix, List<string> paths) {
      if(!catalog.IsObject()) return;
      foreach(var kv in catalog) {
        JSC.JSValue descriptor = kv.Value;
        if(!descriptor.IsObject()) continue;
        string relative = ManifestTreeController.AddDescriptorPath(descriptor) ?? kv.Key;
        string path = prefix == null ? relative : prefix + "." + relative;
        if(descriptor.AsBool("identity", false)) paths.Add(path);
        CollectIdentityFields(descriptor.Field("mi"), path, paths);
      }
    }

    internal static string ResolveMenuIcon(string icon, string fallbackKey, string topicPath) {
      if(!string.IsNullOrWhiteSpace(icon)) {
        if(IconResource.IsAllowedIconPath(icon)) return icon;
        if(icon.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) {
          string dynamicName = DynamicIconName(topicPath, fallbackKey);
          return IconResource.ResolveIconValue(icon, dynamicName) ?? ResolveFallbackIcon(fallbackKey);
        }
        string semanticIcon = IconResource.SemanticIconFileName(icon);
        if(!string.IsNullOrWhiteSpace(semanticIcon)) return "/ide/icons/" + semanticIcon;
      }
      return ResolveFallbackIcon(fallbackKey);
    }

    private static string DynamicIconName(string topicPath, string fallbackKey) {
      string prefix = string.IsNullOrWhiteSpace(topicPath) ? string.Empty : TypeHelper.StripTypeRoot(topicPath).Trim('/') + "/";
      return prefix + fallbackKey;
    }

    private static string ResolveFallbackIcon(string fallbackKey) {
      string fallbackIcon = IconResource.SemanticIconFileName(fallbackKey);
      return string.IsNullOrWhiteSpace(fallbackIcon) ? null : ("/ide/icons/" + fallbackIcon);
    }

    private enum RcUse : ushort {
      None = '0',
      Baned = 'B',
      Shared = 'S',
      Exclusive = 'X',
    }

  }
}
