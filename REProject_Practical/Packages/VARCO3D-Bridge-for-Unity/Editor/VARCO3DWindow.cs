using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using L = NCAI.VARCO3D.Bridge.VARCO3DLoc;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// Dockable VARCO3D window (Window > VARCO3D): connection state, the list
    /// of imported assets, and the import options.
    ///
    /// Pure view over the bridge state — it never owns the server lifecycle.
    /// Connect / Disconnect go through VARCO3DLifecycle.SetConnected (the single
    /// user entry point), and the server keeps running whether this window
    /// is open, closed, or never opened.
    ///
    /// Built with UI Toolkit in code (no UXML/USS assets) to keep the package
    /// self-contained. Sections are stock Foldouts (Inspector look),
    /// and their expanded state persists per user in EditorPrefs. Secondary actions
    /// (web links, UI language) live in the ⋮ menu (IHasCustomMenu).
    /// All user-facing text goes through VARCO3DLoc; when the language changes
    /// the content is rebuilt (see RebuildContent).
    /// </summary>
    internal sealed class VARCO3DWindow : EditorWindow, IHasCustomMenu
    {
        // Menu paths stay English by design (attribute constants, see VARCO3DLoc).
        private const string MenuPath = "Window/VARCO3D";

        // Polling interval for reflecting server state. The server can change
        // state without going through this window (another VARCO3D window,
        // auto-reconnect after a domain reload, self-stop on socket error,
        // bind failure when the port is in use), and it exposes no
        // change event, so we poll. IsRunning is a plain field read — cheap.
        private const long RefreshIntervalMs = 500;

        // Left margin of fields and section text (= the default left margin of
        // UI Toolkit fields).
        private const float BaseIndent = 3;

        // Value column = this share of the content width, like the Inspector
        // (EditorGUIUtility.labelWidth / UI Toolkit aligned fields use 0.45),
        // never narrower than the theme's label min-width.
        private const float LabelWidthRatio = 0.45f;
        // Space between the longest label's text and the checkbox column.
        private const float LabelGap = 8;
        // Room kept right of the column for the checkbox itself (+ scrollbar slack).
        private const float ToggleReserve = 28;

        // Import list: two text lines per row; the list never gets shorter
        // than MinVisibleRows rows, and otherwise fills the window height.
        private const float RowHeight = 34;
        private const int MinVisibleRows = 4;
        // Folder names listed in the delete confirmation before "… and N more".
        private const int MaxDeleteListed = 10;
        // Row icon buttons: size and Unity built-in icon names.
        private const float RowButtonSize = 20;
        private const string RebuildIcon = "Refresh";
        private const string RevealIcon = "FolderOpened Icon";
        private const string DeleteIcon = "TreeEditor.Trash";
        // Pointer travel (px) before a press on a row becomes a drag.
        private const float DragThreshold = 4;

        private const string FoldoutPrefPrefix = "NCAI.VARCO3D.Bridge.Window.Foldout.";

        private static readonly Color ConnectedColor = new Color(0.30f, 0.80f, 0.40f);
        private static readonly Color DisconnectedColor = new Color(0.50f, 0.50f, 0.50f);

        private static readonly VARCO3DLanguage[] LanguageChoices =
        {
            VARCO3DLanguage.Auto,
            VARCO3DLanguage.English,
            VARCO3DLanguage.Korean,
        };

        private ScrollView _scroll;

        // Labels of every option toggle whose value column is aligned by
        // AlignLabelColumn. Reset on each content rebuild.
        private readonly List<Label> _fieldLabels = new List<Label>();

        private VisualElement _statusDot;
        private Label _statusLabel;
        private Button _connectButton;
        private HelpBox _portInUseHint;

        private Foldout _historyFoldout;
        private ListView _historyList;
        private Label _historyEmpty;
        private readonly List<HistoryItem> _items = new List<HistoryItem>();
        // Set by EditorApplication.projectChanged; the list is rescanned on the next poll.
        private bool _historyDirty;
        // Item under a left-button press that has not turned into a drag yet (-1: none).
        private int _pressedIndex = -1;
        private Vector2 _pressPosition;
        // True while the list selection is pushed to Selection, so the
        // resulting selectionChanged does not echo back into the list.
        private bool _pushingSelection;

        private HelpBox _materialWarning;

        /// <summary>One entry of the import list (the list's itemsSource).</summary>
        private sealed class HistoryItem
        {
            public ImportEntry Entry;
            // Loaded once per scan; the prefab (or the .usdz without one).
            public Object Asset;
        }

        /// <summary>
        /// Elements of one row, created once by makeItem and reused by the
        /// ListView for whichever item scrolls into it (bindItem).
        /// </summary>
        private sealed class RowView
        {
            public int Index = -1;
            public Label Title;
            public Label Detail;
            public VisualElement Badge;
            public Label BadgeCount;
            // Rebuild / Reveal / Delete icon buttons, shown on hover or selection.
            public VisualElement Actions;
            public bool Hovered;
        }

        [MenuItem(MenuPath)]
        private static void Open()
        {
            var window = GetWindow<VARCO3DWindow>();
            // Product name — not localized.
            window.titleContent = new GUIContent("VARCO3D");
            // 300px: the longest option label ("Clean up unused files on prefab
            // rebuild", and its Korean text) still fits next to its checkbox.
            window.minSize = new Vector2(300, 200);
            window.Show();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.paddingLeft = 6;
            root.style.paddingRight = 6;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            // Scrollable so the window stays usable when docked in a short panel.
            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.style.flexGrow = 1;
            root.Add(_scroll);
            // Content is at least as tall as the window, so the import list
            // (flex-grow) takes the height the other sections leave. When the
            // window is shorter than the sections need, the list stops at its
            // minimum height and the whole window scrolls instead.
            _scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(evt =>
                _scroll.contentContainer.style.minHeight = evt.newRect.height);

            BuildContent();

            // Scheduled once on the root; RebuildContent only replaces the
            // scroll view's children, so the poll is never registered twice.
            root.schedule.Execute(Refresh).Every(RefreshIntervalMs);

            // Re-align on window resize, and on foldout expand / collapse
            // (content height changes; fields inside a collapsed foldout have
            // no layout until it opens). Only label widths change here, which
            // never resizes the content container, so this cannot loop.
            _scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => AlignLabelColumn());
        }

        private void BuildContent()
        {
            _fieldLabels.Clear();

            _scroll.Add(BuildConnectionSection());
            _scroll.Add(BuildHistorySection());
            _scroll.Add(BuildOptionsSection());

            Refresh();
        }

        /// <summary>
        /// Rebuild every element in the new language. Labels, tooltips and
        /// HelpBox texts are set at construction, so re-creating is simpler and
        /// safer than tracking and re-assigning each string. Keeps the scroll
        /// position; foldout states come back from EditorPrefs.
        /// </summary>
        private void RebuildContent()
        {
            if (_scroll == null) return;

            Vector2 scrollOffset = _scroll.scrollOffset;
            _scroll.Clear();
            BuildContent();
            // The new content has not been laid out yet; restore after layout.
            _scroll.schedule.Execute(() => _scroll.scrollOffset = scrollOffset);
        }

        // ----------------------------------------------------------------
        // Sections
        // ----------------------------------------------------------------

        private VisualElement BuildConnectionSection()
        {
            VisualElement content = CreateFoldoutSection(L.T("section.connection"), "connection",
                out VisualElement section);

            var statusRow = new VisualElement();
            statusRow.style.flexDirection = FlexDirection.Row;
            statusRow.style.alignItems = Align.Center;
            statusRow.style.marginBottom = 6;
            statusRow.style.marginLeft = BaseIndent;

            _statusDot = new VisualElement();
            _statusDot.style.width = 10;
            _statusDot.style.height = 10;
            _statusDot.style.marginRight = 6;
            SetBorderRadius(_statusDot, 5);
            statusRow.Add(_statusDot);

            _statusLabel = new Label();
            statusRow.Add(_statusLabel);
            content.Add(statusRow);

            _connectButton = new Button(OnConnectClicked);
            _connectButton.style.height = 28;
            content.Add(_connectButton);

            // Shown by Refresh when the last Connect could not bind the port
            // (another Unity Editor already has VARCO3D connected).
            // Text depends on the conflict kind; set in Refresh.
            _portInUseHint = new HelpBox(string.Empty, HelpBoxMessageType.Warning);
            _portInUseHint.style.marginTop = 4;
            _portInUseHint.style.display = DisplayStyle.None;
            content.Add(_portInUseHint);

            return section;
        }

        /// <summary>
        /// Assets under Assets/VARCO3DImports/, newest first, in a virtualized
        /// ListView (only visible rows exist, so a long history stays cheap).
        /// Rows follow the Project window's gestures: click / Shift / Ctrl
        /// select (and ping), double-click or Enter opens the prefab, dragging
        /// into the Scene / Hierarchy places it, and the Delete key removes.
        /// Per-row icon buttons (hovered / selected rows) hold Rebuild Prefab,
        /// Show in Explorer and Delete.
        /// </summary>
        private VisualElement BuildHistorySection()
        {
            VisualElement content = CreateFoldoutSection(L.T("section.history"), "history", out VisualElement section);
            _historyFoldout = (Foldout)section;

            // The section takes the free height only while expanded; collapsed,
            // it would leave an empty gap above Options.
            content.style.flexGrow = 1;
            SetHistoryGrow(_historyFoldout.value);
            _historyFoldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == _historyFoldout) SetHistoryGrow(evt.newValue);
            });

            // Usage on the section title's tooltip, not on the whole foldout:
            // a foldout tooltip would also pop up over every row.
            Toggle header = _historyFoldout.Q<Toggle>(className: Foldout.toggleUssClassName);
            if (header != null) header.tooltip = L.T("history.usage");

            _historyEmpty = CreateMutedLabel(L.T("history.empty"));
            content.Add(_historyEmpty);

            _historyList = new ListView
            {
                itemsSource = _items,
                makeItem = MakeRow,
                bindItem = BindRow,
                fixedItemHeight = RowHeight,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.Multiple,
                showBorder = true,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                reorderable = false,
            };
            // Height comes only from the free space (flex-grow from a zero basis)
            // and the minimum. With the default auto basis the list would take
            // the height of all its rows inside the outer ScrollView, never
            // scroll itself, and create every row (no virtualization).
            _historyList.style.flexGrow = 1;
            _historyList.style.flexBasis = 0;
            _historyList.style.minHeight = RowHeight * MinVisibleRows + 2;  // + border
            _historyList.style.marginLeft = BaseIndent;
            _historyList.selectionChanged += _ =>
            {
                OnListSelectionChanged();
                RefreshRowActions();
            };
            _historyList.itemsChosen += OnItemsChosen;

            // Press / drag are handled on the list (trickle-down) rather than on
            // each row: the ListView may capture the pointer on press, and then
            // later move events no longer reach the row element.
            _historyList.RegisterCallback<MouseDownEvent>(OnListMouseDown, TrickleDown.TrickleDown);
            _historyList.RegisterCallback<MouseMoveEvent>(OnListMouseMove, TrickleDown.TrickleDown);
            _historyList.RegisterCallback<MouseUpEvent>(_ => _pressedIndex = -1, TrickleDown.TrickleDown);
            // Delete key. The editor turns it into the "SoftDelete" / "Delete"
            // commands (Edit > Delete) and sends them to the focused window.
            _historyList.RegisterCallback<ValidateCommandEvent>(OnValidateCommand);
            _historyList.RegisterCallback<ExecuteCommandEvent>(OnExecuteCommand);
            content.Add(_historyList);

            RebuildHistoryList();
            return section;
        }

        private void SetHistoryGrow(bool expanded) =>
            _historyFoldout.style.flexGrow = expanded ? 1 : 0;

        private VisualElement BuildOptionsSection()
        {
            VARCO3DSettings s = VARCO3DSettings.instance;
            VisualElement content = CreateFoldoutSection(L.T("section.options"), "options", out VisualElement section);

            // Shown by Refresh only when the active render pipeline gets no
            // material. The normal case (Standard / URP/Lit / HDRP/Lit) is not
            // something the user can change here, so it is not shown.
            _materialWarning = new HelpBox(L.T("hint.builtInMaterial.unsupported"), HelpBoxMessageType.Warning);
            _materialWarning.style.marginBottom = 4;
            _materialWarning.style.display = DisplayStyle.None;
            content.Add(_materialWarning);

            // One flat list: with one option per topic, group headers only added
            // height. Each label names when it applies (on import / on rebuild).
            AddOptionToggle(content, L.T("option.placeInScene"), s.PlaceInScene,
                v => s.PlaceInScene = v, L.T("option.placeInScene.tooltip"));
            AddOptionToggle(content, L.T("option.createHumanoid"), s.CreateHumanoidAvatar,
                v => s.CreateHumanoidAvatar = v, L.T("option.createHumanoid.tooltip"));
            AddOptionToggle(content, L.T("option.cleanupUnused"), s.CleanupUnusedOnRebuild,
                v => s.CleanupUnusedOnRebuild = v, L.T("option.cleanupUnused.tooltip"));

            return section;
        }

        private void AddOptionToggle(VisualElement parent, string label, bool value,
            System.Action<bool> setter, string tooltip)
        {
            var toggle = new Toggle(label) { value = value, tooltip = tooltip };
            toggle.style.marginLeft = BaseIndent;
            RegisterFieldLabel(toggle.labelElement);
            toggle.RegisterValueChangedCallback(evt => setter(evt.newValue));
            parent.Add(toggle);
        }

        // ----------------------------------------------------------------
        // Import list
        // ----------------------------------------------------------------

        private void RebuildHistoryList()
        {
            if (_historyList == null) return;
            _historyDirty = false;
            _pressedIndex = -1;

            _items.Clear();
            foreach (ImportEntry entry in VARCO3DImportHistory.Scan())
                _items.Add(new HistoryItem { Entry = entry, Asset = AssetDatabase.LoadMainAssetAtPath(entry.MainPath) });

            bool empty = _items.Count == 0;
            _historyEmpty.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            _historyList.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _historyFoldout.text = empty
                ? L.T("section.history")
                : $"{L.T("section.history")} ({_items.Count})";

            _historyList.Rebuild();
            SyncListSelection();
        }

        private VisualElement MakeRow()
        {
            var view = new RowView();
            var root = new VisualElement { userData = view };
            root.style.flexDirection = FlexDirection.Row;
            root.style.alignItems = Align.Center;
            root.style.flexGrow = 1;
            root.style.paddingLeft = 4;
            root.style.paddingRight = 4;

            var text = new VisualElement();
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.style.minWidth = 0;
            view.Title = new Label();
            view.Title.style.unityFontStyleAndWeight = FontStyle.Bold;
            SetSingleLine(view.Title);
            text.Add(view.Title);
            view.Detail = CreateMutedLabel(string.Empty);
            view.Detail.style.marginLeft = 0;
            SetSingleLine(view.Detail);
            text.Add(view.Detail);
            root.Add(text);

            view.Badge = new VisualElement();
            view.Badge.style.flexDirection = FlexDirection.Row;
            view.Badge.style.alignItems = Align.Center;
            view.Badge.style.flexShrink = 0;
            view.Badge.style.marginLeft = 4;
            var icon = new Image
            {
                image = EditorGUIUtility.IconContent("console.warnicon.sml").image,
                scaleMode = ScaleMode.ScaleToFit,
            };
            icon.style.width = 16;
            icon.style.height = 16;
            view.Badge.Add(icon);
            view.BadgeCount = new Label();
            view.Badge.Add(view.BadgeCount);
            // Click copies the warnings (e.g. to send to support); the tooltip
            // shows only the first few.
            view.Badge.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (view.Index >= 0 && view.Index < _items.Count)
                    EditorGUIUtility.systemCopyBuffer = string.Join("\n", _items[view.Index].Entry.Warnings);
            });
            root.Add(view.Badge);

            view.Actions = new VisualElement();
            view.Actions.style.flexDirection = FlexDirection.Row;
            view.Actions.style.flexShrink = 0;
            view.Actions.style.marginLeft = 4;
            view.Actions.Add(CreateRowButton(view, RebuildIcon, L.T("history.menu.rebuild"),
                item => RebuildItems(new[] { item })));
            view.Actions.Add(CreateRowButton(view, RevealIcon, RevealLabel(),
                item => EditorUtility.RevealInFinder(item.Entry.MainPath)));
            view.Actions.Add(CreateRowButton(view, DeleteIcon, L.T("history.menu.delete"),
                item => DeleteItems(new List<HistoryItem> { item })));
            root.Add(view.Actions);

            root.RegisterCallback<MouseEnterEvent>(_ => { view.Hovered = true; UpdateRowActions(view); });
            root.RegisterCallback<MouseLeaveEvent>(_ => { view.Hovered = false; UpdateRowActions(view); });
            return root;
        }

        /// <summary>
        /// Flat icon button acting on the row's item, like the small icon
        /// buttons in Unity's own lists (no frame, highlight on hover).
        /// The action runs after the click event: Rebuild shows a progress bar
        /// and Delete a modal dialog, neither of which should run inside
        /// event dispatch.
        /// </summary>
        private Button CreateRowButton(RowView view, string iconName, string tooltip, System.Action<HistoryItem> action)
        {
            var button = new Button { tooltip = tooltip };
            button.clicked += () =>
            {
                if (view.Index < 0 || view.Index >= _items.Count) return;
                HistoryItem item = _items[view.Index];
                rootVisualElement.schedule.Execute(() => action(item));
            };
            button.style.width = RowButtonSize;
            button.style.height = RowButtonSize;
            button.style.marginLeft = 1;
            button.style.marginRight = 0;
            button.style.paddingLeft = 1;
            button.style.paddingRight = 1;
            button.style.paddingTop = 1;
            button.style.paddingBottom = 1;
            button.style.borderLeftWidth = 0;
            button.style.borderRightWidth = 0;
            button.style.borderTopWidth = 0;
            button.style.borderBottomWidth = 0;
            button.style.backgroundColor = Color.clear;
            SetBorderRadius(button, 3);
            button.RegisterCallback<MouseEnterEvent>(_ => button.style.backgroundColor =
                EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.15f) : new Color(0f, 0f, 0f, 0.12f));
            button.RegisterCallback<MouseLeaveEvent>(_ => button.style.backgroundColor = Color.clear);

            var icon = new Image { image = LoadIcon(iconName), scaleMode = ScaleMode.ScaleToFit };
            icon.style.flexGrow = 1;
            icon.pickingMode = PickingMode.Ignore;
            button.Add(icon);
            return button;
        }

        /// <summary>Built-in editor icon; the d_ variant on the dark skin when it exists.</summary>
        private static Texture LoadIcon(string name)
        {
            if (EditorGUIUtility.isProSkin)
            {
                Texture dark = EditorGUIUtility.FindTexture("d_" + name);
                if (dark != null) return dark;
            }
            return EditorGUIUtility.FindTexture(name);
        }

        /// <summary>
        /// Row buttons appear on the hovered row and on selected rows, so the
        /// list stays readable and the title keeps the full width otherwise.
        /// </summary>
        private void UpdateRowActions(RowView view)
        {
            bool show = view.Hovered || (view.Index >= 0 && _historyList.selectedIndices.Contains(view.Index));
            view.Actions.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Re-evaluate the buttons of every row currently built (visible rows only).</summary>
        private void RefreshRowActions()
        {
            if (_historyList == null) return;
            _historyList.Query<VisualElement>().Where(e => e.userData is RowView)
                .ForEach(e => UpdateRowActions((RowView)e.userData));
        }

        private void BindRow(VisualElement element, int index)
        {
            var view = (RowView)element.userData;
            view.Index = index;
            ImportEntry entry = _items[index].Entry;

            // Folder name, not ShortName: a re-sent asset lands in {short}_1, and
            // both rows must be told apart.
            view.Title.text = System.IO.Path.GetFileName(entry.Folder);
            view.Detail.text = DetailText(entry);

            bool warned = entry.Warnings.Length > 0;
            view.Badge.style.display = warned ? DisplayStyle.Flex : DisplayStyle.None;
            view.BadgeCount.text = warned ? entry.Warnings.Length.ToString() : string.Empty;
            view.Badge.tooltip = warned ? WarningTooltip(entry.Warnings) : null;
            UpdateRowActions(view);
        }

        private static void SetSingleLine(Label label)
        {
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.overflow = Overflow.Hidden;
        }

        private static string DetailText(ImportEntry entry)
        {
            string time = entry.ImportedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            if (entry.PrefabPath == null)
                return $"{time} · {L.T("history.noPrefab")}";
            string rig = entry.Rig == RigKind.Humanoid ? L.T("history.rig.humanoid")
                : entry.Rig == RigKind.Generic ? L.T("history.rig.generic")
                : entry.Rig == RigKind.Static ? L.T("history.rig.static")
                : null;
            return rig != null ? $"{rig} · {time}" : time;
        }

        private static string WarningTooltip(string[] warnings)
        {
            // Long lists would make an unreadable tooltip; clicking the badge
            // copies all of them.
            const int maxLines = 8;
            var lines = new List<string>();
            for (int i = 0; i < warnings.Length && i < maxLines; i++)
                lines.Add("• " + warnings[i]);
            if (warnings.Length > maxLines)
                lines.Add(L.T("history.moreWarnings", warnings.Length - maxLines));
            lines.Add(string.Empty);
            lines.Add(L.T("history.copyWarningsHint"));
            return string.Join("\n", lines);
        }

        /// <summary>Index of the row under an event target, or -1 (empty area, border).</summary>
        private static int RowIndexOf(IEventHandler target)
        {
            for (var e = target as VisualElement; e != null; e = e.parent)
            {
                if (e.userData is RowView view) return view.Index;
            }
            return -1;
        }

        private List<HistoryItem> SelectedItems()
        {
            var selected = new List<HistoryItem>();
            foreach (int i in _historyList.selectedIndices)
            {
                if (i >= 0 && i < _items.Count) selected.Add(_items[i]);
            }
            return selected;
        }

        // ---- Selection (list <-> editor) ----

        /// <summary>
        /// List → editor: the selected rows become the editor selection, so the
        /// Inspector shows them; a single one is also pinged in the Project window.
        /// </summary>
        private void OnListSelectionChanged()
        {
            var objects = new List<Object>();
            foreach (HistoryItem item in SelectedItems())
            {
                if (item.Asset != null) objects.Add(item.Asset);
            }
            _pushingSelection = true;
            try { Selection.objects = objects.ToArray(); }
            finally { _pushingSelection = false; }
            if (objects.Count == 1) EditorGUIUtility.PingObject(objects[0]);
        }

        /// <summary>
        /// Editor → list: rows whose prefab (or .usdz) is selected elsewhere,
        /// e.g. in the Project window, are shown as selected.
        /// </summary>
        private void SyncListSelection()
        {
            if (_historyList == null || _pushingSelection) return;
            var selected = new HashSet<Object>(Selection.objects);
            var indices = new List<int>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Asset != null && selected.Contains(_items[i].Asset)) indices.Add(i);
            }
            _historyList.SetSelectionWithoutNotify(indices);
            RefreshRowActions();
        }

        // ---- Open / drag ----

        /// <summary>Double-click or Enter: open the (first) prefab, as the Project window does.</summary>
        private void OnItemsChosen(IEnumerable<object> chosen)
        {
            foreach (object o in chosen)
            {
                if (o is HistoryItem item && item.Entry.PrefabPath != null && item.Asset != null)
                {
                    AssetDatabase.OpenAsset(item.Asset);
                    return;
                }
            }
        }

        private void OnListMouseDown(MouseDownEvent evt)
        {
            // A press on a row button (or the warning badge) is a click, not a drag.
            bool onControl = false;
            for (var e = evt.target as VisualElement; e != null && !(e.userData is RowView); e = e.parent)
            {
                if (e is Button) { onControl = true; break; }
            }
            _pressedIndex = evt.button == 0 && evt.clickCount == 1 && !onControl ? RowIndexOf(evt.target) : -1;
            _pressPosition = evt.mousePosition;
        }

        /// <summary>
        /// A press that moves past the threshold becomes an asset drag, exactly
        /// like dragging prefabs from the Project window: the Scene view and
        /// Hierarchy then place them. Dragging a selected row drags the whole
        /// selection. A .usdz without a prefab is not dragged — it is a plain
        /// file that would place nothing.
        /// </summary>
        private void OnListMouseMove(MouseMoveEvent evt)
        {
            if (_pressedIndex < 0 || (evt.pressedButtons & 1) == 0) return;
            if ((evt.mousePosition - _pressPosition).sqrMagnitude < DragThreshold * DragThreshold) return;
            int pressed = _pressedIndex;
            _pressedIndex = -1;
            if (pressed >= _items.Count) return;

            var dragged = new List<HistoryItem>();
            if (_historyList.selectedIndices.Contains(pressed)) dragged.AddRange(SelectedItems());
            else dragged.Add(_items[pressed]);

            var objects = new List<Object>();
            var paths = new List<string>();
            foreach (HistoryItem item in dragged)
            {
                if (item.Entry.PrefabPath == null || item.Asset == null) continue;
                objects.Add(item.Asset);
                paths.Add(item.Entry.PrefabPath);
            }
            if (objects.Count == 0) return;

            DragAndDrop.PrepareStartDrag();
            DragAndDrop.objectReferences = objects.ToArray();
            DragAndDrop.paths = paths.ToArray();
            DragAndDrop.StartDrag(objects.Count == 1 ? objects[0].name : $"{objects.Count} prefabs");
            evt.StopPropagation();
        }

        // ---- Rebuild / delete ----

        private static void RebuildItems(IEnumerable<HistoryItem> items)
        {
            var paths = new List<string>();
            foreach (HistoryItem item in items)
            {
                if (VARCO3DUsdzImporter.IsRebuildable(item.Entry.UsdzPath)) paths.Add(item.Entry.UsdzPath);
            }
            if (paths.Count > 0)
                VARCO3DUsdzImporter.RebuildPrefabs(paths, VARCO3DSettings.instance.CleanupUnusedOnRebuild);
        }

        private static bool IsDeleteCommand(string name) => name == "SoftDelete" || name == "Delete";

        private void OnValidateCommand(ValidateCommandEvent evt)
        {
            if (IsDeleteCommand(evt.commandName) && SelectedItems().Count > 0) evt.StopPropagation();
        }

        private void OnExecuteCommand(ExecuteCommandEvent evt)
        {
            if (!IsDeleteCommand(evt.commandName)) return;
            List<HistoryItem> selected = SelectedItems();
            if (selected.Count == 0) return;
            evt.StopPropagation();
            // Deferred: a modal dialog inside the command dispatch can leave the
            // event system in a pressed state.
            rootVisualElement.schedule.Execute(() => DeleteItems(selected));
        }

        /// <summary>
        /// Move whole import folders to the OS trash (recoverable), after the
        /// same kind of confirmation as Delete in the Project window. The list
        /// updates through projectChanged.
        /// </summary>
        private static void DeleteItems(List<HistoryItem> selected)
        {
            var folders = new List<string>();
            foreach (HistoryItem item in selected)
            {
                if (AssetDatabase.IsValidFolder(item.Entry.Folder)) folders.Add(item.Entry.Folder);
            }
            if (folders.Count == 0) return;

            var listed = new List<string>();
            for (int i = 0; i < folders.Count && i < MaxDeleteListed; i++) listed.Add(folders[i]);
            if (folders.Count > MaxDeleteListed) listed.Add(L.T("dialog.delete.more", folders.Count - MaxDeleteListed));

            if (!EditorUtility.DisplayDialog(L.T("dialog.delete.title"),
                    L.T("dialog.delete.message", folders.Count, string.Join("\n", listed)),
                    L.T("dialog.delete.ok"), L.T("dialog.cancel")))
                return;

            var failed = new List<string>();
            AssetDatabase.MoveAssetsToTrash(folders.ToArray(), failed);
            foreach (string path in failed)
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Could not move '{path}' to the trash.");
        }

        /// <summary>The OS file browser's name, as in Unity's own context menus.</summary>
        private static string RevealLabel()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor: return L.T("history.menu.revealWindows");
                case RuntimePlatform.OSXEditor: return L.T("history.menu.revealMac");
                default: return L.T("history.menu.revealOther");
            }
        }

        // ----------------------------------------------------------------
        // ⋮ menu (IHasCustomMenu)
        // ----------------------------------------------------------------

        /// <summary>
        /// Entries of the window's ⋮ (more options) menu, built each time the
        /// menu opens. Hosts the secondary actions so the window body stays
        /// focused on imports:
        ///   - web links
        ///   - per-user UI language (EditorPrefs, not the shared project
        ///     settings). Languages are listed in their own language (English /
        ///     한국어) so a user who switched by mistake can find their way back.
        /// </summary>
        public void AddItemsToMenu(GenericMenu menu)
        {
            menu.AddItem(new GUIContent(L.T("link.openWeb")), false,
                () => Application.OpenURL(VARCO3DConstants.WebUrl));
            menu.AddItem(new GUIContent(L.T("link.openGuide")), false,
                () => Application.OpenURL(VARCO3DConstants.GuideUrl));
            menu.AddSeparator("");

            string group = L.T("language.label");
            foreach (VARCO3DLanguage language in LanguageChoices)
            {
                VARCO3DLanguage captured = language;
                // Setting the preference raises LanguageChanged → OnLanguageChanged.
                menu.AddItem(new GUIContent($"{group}/{L.LanguageDisplayName(language)}"),
                    L.Preference == language, () => L.Preference = captured);
            }
        }

        // ----------------------------------------------------------------
        // State
        // ----------------------------------------------------------------

        private void OnEnable()
        {
            Selection.selectionChanged += SyncListSelection;
            EditorApplication.projectChanged += OnProjectChanged;
            L.LanguageChanged += OnLanguageChanged;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= SyncListSelection;
            EditorApplication.projectChanged -= OnProjectChanged;
            L.LanguageChanged -= OnLanguageChanged;
        }

        // Imports, rebuilds, deletes and VCS updates all end up here; the
        // rescan waits for the next poll so a burst of changes costs one scan.
        private void OnProjectChanged() => _historyDirty = true;

        private void OnLanguageChanged()
        {
            // Deferred so the rebuild never runs inside the menu / event
            // callback that raised the change.
            rootVisualElement.schedule.Execute(RebuildContent);
        }

        private void OnConnectClicked()
        {
            VARCO3DLifecycle.SetConnected(!VARCO3DServer.IsRunning);
            Refresh();
        }

        private void Refresh()
        {
            // CreateGUI may not have run yet (e.g., window restored from layout).
            if (_connectButton == null) return;

            bool running = VARCO3DServer.IsRunning;
            _statusDot.style.backgroundColor = running ? ConnectedColor : DisconnectedColor;
            _statusLabel.text = running
                ? L.T("status.connected", VARCO3DServer.Port)
                : L.T("status.disconnected");
            _connectButton.text = running ? L.T("button.disconnect") : L.T("button.connect");
            PortConflict conflict = running ? PortConflict.None : VARCO3DServer.LastPortConflict;
            _portInUseHint.style.display = conflict == PortConflict.None ? DisplayStyle.None : DisplayStyle.Flex;
            if (conflict != PortConflict.None)
                _portInUseHint.text = L.T(conflict == PortConflict.OtherBridge ? "hint.portInUse" : "hint.portStale",
                    VARCO3DServer.Port);

            // The active render pipeline can change while the window is open
            // (Graphics / Quality settings).
            LitTarget target = LitTarget.For(VARCO3DRenderPipeline.Detect());
            _materialWarning.style.display = target == null ? DisplayStyle.Flex : DisplayStyle.None;

            if (_historyDirty) RebuildHistoryList();
        }

        // ----------------------------------------------------------------
        // Layout helpers
        // ----------------------------------------------------------------

        // Layout follows the stock Inspector look (plain foldouts, bold group labels).

        /// <summary>
        /// Track a field label for AlignLabelColumn. Labels longer than the
        /// column are clipped with "…", as in the Inspector — the full meaning
        /// is in the tooltip.
        /// </summary>
        private void RegisterFieldLabel(Label label)
        {
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            _fieldLabels.Add(label);
        }

        // Theme min-width of a field label, read once before we override it.
        private float _themeLabelMinWidth;

        /// <summary>
        /// Inspector-style value column: every checkbox starts at the same x,
        /// and that x follows the window width (45% of the content, at least
        /// the theme label min-width and the longest label). The theme alone
        /// only sets a min-width, so long labels would push their checkbox
        /// right and the column would never widen.
        /// UI Toolkit's own aligned-field class is not used: it measures
        /// against an InspectorElement ancestor, which this window has not.
        /// </summary>
        private void AlignLabelColumn()
        {
            if (_scroll == null || _fieldLabels.Count == 0) return;
            Rect content = _scroll.contentContainer.worldBound;
            if (float.IsNaN(content.width) || content.width <= 0) return;

            var shown = new List<Label>();
            float labelLeft = float.MaxValue;
            foreach (Label label in _fieldLabels)
            {
                if (label.panel == null || !IsDisplayed(label)) continue;
                float x = label.worldBound.x;
                if (float.IsNaN(x)) continue;
                shown.Add(label);
                labelLeft = Mathf.Min(labelLeft, x);
            }
            if (shown.Count == 0) return;

            if (_themeLabelMinWidth <= 0)
            {
                float themeMin = shown[0].resolvedStyle.minWidth.value;
                _themeLabelMinWidth = themeMin > 0 ? themeMin : 120;
            }

            // Never narrower than the longest label (text + padding),
            // so no label is clipped while the window has room. The column
            // still stops short of the right edge so the checkbox stays visible;
            // only a window too narrow for that clips labels (full text in the tooltip).
            float longest = 0;
            foreach (Label label in shown)
            {
                float text = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined,
                    0, VisualElement.MeasureMode.Undefined).x;
                if (float.IsNaN(text)) continue;
                float needed = label.worldBound.x - labelLeft + label.resolvedStyle.paddingLeft
                    + label.resolvedStyle.paddingRight + text + LabelGap;
                longest = Mathf.Max(longest, needed);
            }

            float columnX = Mathf.Max(labelLeft + _themeLabelMinWidth, content.x + content.width * LabelWidthRatio);
            columnX = Mathf.Max(columnX, labelLeft + longest);
            columnX = Mathf.Min(columnX, content.xMax - ToggleReserve);
            foreach (Label label in shown)
            {
                float width = Mathf.Round(columnX - label.worldBound.x);
                if (Mathf.Approximately(label.resolvedStyle.width, width)) continue;
                label.style.width = width;
                label.style.minWidth = width;
                label.style.maxWidth = width;
            }
        }

        /// <summary>False inside a collapsed foldout (or any hidden ancestor).</summary>
        private static bool IsDisplayed(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
            }
            return true;
        }

        /// <summary>
        /// Stock Foldout section with a bold title; returns the content container
        /// (indented by the Foldout's default style). The expanded state is a
        /// per-user UI preference in EditorPrefs (like the language), so it
        /// survives reopen, domain reload, language switch and editor restart.
        /// </summary>
        private static VisualElement CreateFoldoutSection(string title, string key, out VisualElement section)
        {
            string prefKey = FoldoutPrefPrefix + key;
            var foldout = new Foldout { text = title, value = EditorPrefs.GetBool(prefKey, true) };
            foldout.style.marginTop = 2;
            foldout.style.marginBottom = 4;

            Toggle header = foldout.Q<Toggle>(className: Foldout.toggleUssClassName);
            if (header != null) header.style.unityFontStyleAndWeight = FontStyle.Bold;

            foldout.RegisterValueChangedCallback(evt =>
            {
                // Toggles inside the section raise ChangeEvent<bool> that bubbles
                // up through the foldout; react only to the foldout's own.
                if (evt.target == foldout) EditorPrefs.SetBool(prefKey, evt.newValue);
            });

            section = foldout;
            return foldout.contentContainer;
        }

        /// <summary>Secondary text (hints, row details), dimmed like Inspector help text.</summary>
        private static Label CreateMutedLabel(string text)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.opacity = 0.7f;
            label.style.marginLeft = BaseIndent;
            return label;
        }

        private static void SetBorderRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}
