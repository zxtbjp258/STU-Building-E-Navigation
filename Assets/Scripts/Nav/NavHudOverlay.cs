using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

public sealed class NavHudOverlay
{
    public bool DrawerOpen = false;
    public string SearchQuery = string.Empty;
    public int TowerFilterIndex = 0;    // 0=全部, 1=南栋, 2=北栋
    public int CategoryFilterIndex = 0; // 0=全部, 1=教室, 2=卫生间, 3=电梯, 4=楼梯, 5=开水房
    public bool IsPickingStart { get; private set; }

    public struct RouteStep
    {
        public int Floor;
        public Vector3 FocusPos;
        public string LabelZh;
        public string LabelEn;
        public bool IsTransit;
    }

    public struct HudState
    {
        public bool IsEnglish;
        public int ViewedFloor;
        public int StartFloor;
        public int DestFloor;
        public int ActiveDestIndex;
        public bool Is25D;
        public bool HasRoute;
        public bool DemoPlaying;
        public float SpeedMultiplier;
        public string StartLabel;
        public string DestinationLabel;
        public float TotalMeters;
        public string RouteSummary;
        public List<RouteStep> RouteSteps;
        public string StatusHint;
        public List<int> AvailableFloors;
        public bool AvoidStairs;
        public bool AvoidElevators;
    }

    public struct DestinationItem
    {
        public int Index;
        public int Floor;
        public bool IsNorth;
        public int Category; // 1=教室, 2=卫生间, 3=电梯, 4=楼梯, 5=开水房
        public string DisplayNameZh;
        public string DisplayNameEn;
        public string SubtitleZh;
        public string SubtitleEn;
        public string MapLabelZh;
        public string MapLabelEn;
        public Vector3 WorldPos;
        public Vector2 WorldSizeXZ;
        public string SearchBlob;
    }

    public struct HudActions
    {
        public Action<int> OnSelectFloor;
        public Action<int> OnSelectDestination;
        public Action<int> OnSelectStart;
        public Action OnSwapEndpoints;
        public Action<int, Vector3> OnFocusRouteStep;
        public Action OnResetNorth;
        public Action OnToggleLanguage;
        public Action OnToggleDemoPlay;
        public Action OnCycleSpeed;
        public Action OnCancelRoute;
        public Action OnClearEndpoints;
        public Action OnToggleAvoidStairs;
        public Action OnToggleAvoidElevators;
    }

    readonly List<Texture2D> ownedTextures = new List<Texture2D>();
    readonly List<UnityEngine.Object> ownedAssets = new List<UnityEngine.Object>();
    readonly List<Rect> placedLabelRects = new List<Rect>();
    readonly List<Button> roomPool = new List<Button>();
    readonly List<Button> facilityPool = new List<Button>();
    readonly List<int> roomOrderByArea = new List<int>();
    readonly List<Label> transitPool = new List<Label>();
    readonly Dictionary<int, Button> floorButtons = new Dictionary<int, Button>();
    readonly Dictionary<int, Label> floorBtnLabels = new Dictionary<int, Label>();
    readonly Dictionary<int, VisualElement> floorStartDots = new Dictionary<int, VisualElement>();
    readonly Dictionary<int, VisualElement> floorDestDots = new Dictionary<int, VisualElement>();

    GameObject uiDocObj;
    UIDocument uiDoc;
    PanelSettings panelSettings;
    VisualElement root;
    VisualElement mapLabelsLayer;

    // 左侧双层液态玻璃：顶部精简胶囊 + 下方弹出房间选卡
    VisualElement leftColumnStack;
    VisualElement leftTopWrap;
    VisualElement leftTopCard;
    Button toggleSheetBtn;
    VisualElement toggleSheetIcon;
    Button btnStartSlot;
    Label startSlotLabel;
    Button btnSwap;
    VisualElement swapIcon;
    VisualElement roomSheetWrap;
    VisualElement roomSheetCard;
    VisualElement pickModeBanner;
    Label pickModeLabel;
    Label brandTitleLabel;
    Label brandSubLabel;
    // 移动端竖屏专属控件（PC 横屏全部 display:none，零影响）
    Button mobileBrandPill;
    Button mobileRouteToggleBtn;
    VisualElement mobileRouteToggleIcon;
    VisualElement mobileSheetHeader;
    Label mobileSheetTitle;
    VisualElement mobilePeekDock;
    readonly Button[] mobileQuickBtns = new Button[5];
    readonly Label[] mobileQuickLabels = new Label[5];
    VisualElement routeSheetHandle;
    Button mobileRouteCloseBtn;
    float sheetDragStartY;
    bool sheetDragging;
    float peekDragStartY;
    bool peekDragging;
    VisualElement searchBox;
    TextField searchField;
    Label searchPlaceholder;
    Button searchClearBtn;
    Label listSectionLabel;
    ScrollView roomListScroll;
    readonly Button[] categoryChips = new Button[6];
    readonly Button[] towerBtns = new Button[3];
    VisualElement prefRow;
    Button btnAvoidStairs;
    VisualElement boxAvoidStairs;
    Label lblAvoidStairs;
    Button btnAvoidElevators;
    VisualElement boxAvoidElevators;
    Label lblAvoidElevators;

    // 右上工具组 & 右侧楼层条
    VisualElement topRightTools;
    Button compassBtn;
    VisualElement compassNeedle;
    Button toolsMenuBtn;
    VisualElement toolsMenuIcon;
    VisualElement topRightToolsDrawer;
    bool toolsMenuExpanded = false;
    Button btnToggleLang;
    Label btnToggleLangLabel;
    Button clearBtn;
    Button helpBtn;
    VisualElement floorRailWrap;
    VisualElement floorRail;

    // 底部路线卡 & 状态提示
    VisualElement bottomRouteWrap;
    VisualElement bottomCard;
    VisualElement routeActionsRow;
    Label routeTitleLabel;
    VisualElement routeStepsRow;
    Button btnDemoPlay;
    Button btnSpeed;
    Label toastLabel;
    float toastTimer;

    // 地图投影常驻浮标
    VisualElement startPill;
    Label startPillText;
    VisualElement destPin;

    // 图标与阴影贴图
    Texture2D texCardShadow;
    Texture2D texCircleShadow;
    Texture2D texSearch;
    Texture2D texCompass;
    Texture2D texGear;
    Texture2D texGearActive;
    Texture2D texEraser;
    Texture2D texRoom;
    Texture2D texRestroom;
    Texture2D texElevator;
    Texture2D texStair;
    Texture2D texWater;
    Texture2D texDestPin;
    Texture2D texChevronDown;
    Texture2D texChevronUp;
    Texture2D texSwap;
    Texture2D texCheck;

    HudState lastState;
    List<DestinationItem> cachedItems = new List<DestinationItem>();
    HudActions cachedActions;
    bool stateDirty = true;
    bool listDirty = true;
    int lastListFloor = int.MinValue;
    int lastListTower = -1;
    int lastListCategory = -1;
    int lastListDestIdx = int.MinValue;
    bool lastListLang;
    string lastListQuery;
    int cachedRoomAreaCount = -1;
    bool railsBuilt;
    int lastScreenW = -1;
    int lastScreenH = -1;
    float lastPanelW = -1.0f;
    float lastPanelH = -1.0f;
    Rect lastSafeArea;
    bool isPortraitLayout;
    float safeTopPanel;
    float safeBottomPanel;
    float lastRouteCardH = -1.0f;

    public bool IsPortraitLayout => isPortraitLayout;
    public bool HasSeenTouchInput { get; set; }
    public bool ForceMobilePreview { get; set; }
    bool IsTouchDevice => UnityEngine.Device.Application.isMobilePlatform || HasSeenTouchInput || ForceMobilePreview;

    public bool IsSearchFocused
    {
        get
        {
            if (searchField == null || root == null || root.focusController == null) return false;
            Focusable focused = root.focusController.focusedElement;
            if (focused == null) return false;
            if (focused == searchField) return true;
            VisualElement ve = focused as VisualElement;
            while (ve != null)
            {
                if (ve == searchField) return true;
                ve = ve.parent;
            }
            return false;
        }
    }

    public void Initialize(Transform parent)
    {
        CreateTextures();

        uiDocObj = new GameObject("NavUiDocument");
        uiDocObj.SetActive(false);
        if (parent != null)
        {
            uiDocObj.transform.SetParent(parent, false);
        }

        uiDoc = uiDocObj.AddComponent<UIDocument>();
        PanelSettings template = Resources.Load<PanelSettings>("UI/NavPanelSettings");
        panelSettings = template != null
            ? UnityEngine.Object.Instantiate(template)
            : ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1440, 900);
        panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match = 0.5f;
        panelSettings.sortingOrder = 10;
        if (panelSettings.themeStyleSheet == null)
        {
            ThemeStyleSheet theme = Resources.Load<ThemeStyleSheet>("UI/NavHudTheme");
            if (theme != null) panelSettings.themeStyleSheet = theme;
        }
        if (panelSettings.textSettings == null)
        {
            PanelTextSettings ts = Resources.Load<PanelTextSettings>("UI/NavPanelTextSettings");
            if (ts != null) panelSettings.textSettings = ts;
        }
        ownedAssets.Add(panelSettings);

        uiDoc.panelSettings = panelSettings;
        uiDocObj.SetActive(true);

        root = uiDoc.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;

        StyleSheet uss = Resources.Load<StyleSheet>("UI/NavHud");
        if (uss != null)
        {
            root.styleSheets.Add(uss);
        }

        ApplyChineseFont();
        BuildVisualTree();
    }

    public void ShowToast(string message, float duration = 2.6f)
    {
        if (toastLabel == null || string.IsNullOrEmpty(message)) return;
        toastLabel.text = message;
        toastLabel.style.display = DisplayStyle.Flex;
        toastTimer = duration;
    }

    public void ExitStartPickMode()
    {
        IsPickingStart = false;
        stateDirty = true;
    }

    public void ClosePickerAfterSelect()
    {
        IsPickingStart = false;
        DrawerOpen = false;
        stateDirty = true;
    }

    public void BlurSearch()
    {
        searchField?.Blur();
    }

    public void SyncState(HudState state, List<DestinationItem> items, HudActions actions)
    {
        cachedActions = actions;
        if (items != null)
        {
            bool itemsChanged = !ReferenceEquals(cachedItems, items) || cachedRoomAreaCount != items.Count;
            cachedItems = items;
            if (itemsChanged) RebuildRoomAreaOrder();
        }

        if (!railsBuilt && state.AvailableFloors != null && state.AvailableFloors.Count > 0)
        {
            BuildFloorRail(state.AvailableFloors);
            railsBuilt = true;
        }

        bool floorChanged = lastState.ViewedFloor != state.ViewedFloor;
        bool langChanged = lastState.IsEnglish != state.IsEnglish;
        bool routeChanged = lastState.HasRoute != state.HasRoute ||
                            lastState.ActiveDestIndex != state.ActiveDestIndex ||
                            lastState.DestFloor != state.DestFloor ||
                            lastState.ViewedFloor != state.ViewedFloor ||
                            !string.Equals(lastState.RouteSummary, state.RouteSummary, StringComparison.Ordinal) ||
                            Mathf.Abs(lastState.TotalMeters - state.TotalMeters) > 0.05f;

        if (langChanged || stateDirty)
        {
            ApplyLanguageStrings(state.IsEnglish);
        }

        if (floorChanged || langChanged || stateDirty)
        {
            brandSubLabel.text = state.ViewedFloor + "F";
            if (mobileBrandPill != null)
            {
                mobileBrandPill.text = (state.IsEnglish ? "Bldg E " : "E栋 ") + state.ViewedFloor + "F";
            }
        }

        // 顶部起终点胶囊与弹出式液态玻璃房间卡
        if (startSlotLabel != null)
        {
            startSlotLabel.text = string.IsNullOrEmpty(state.StartLabel)
                ? (state.IsEnglish ? "Pick start point" : "选择出发地")
                : state.StartLabel;
        }
        if (btnStartSlot != null) SetClass(btnStartSlot, "slot-btn-start--active", IsPickingStart);
        if (btnSwap != null)
        {
            btnSwap.SetEnabled(state.HasRoute);
            SetClass(btnSwap, "swap-btn--disabled", !state.HasRoute);
        }
        if (toggleSheetIcon != null)
        {
            toggleSheetIcon.style.backgroundImage = new StyleBackground(DrawerOpen ? texChevronUp : texChevronDown);
        }
        if (mobileRouteToggleIcon != null)
        {
            mobileRouteToggleIcon.style.backgroundImage = new StyleBackground(DrawerOpen ? texChevronUp : texChevronDown);
        }
        bool pickingStartNow = IsPickingStart || (IsTouchDevice && state.StartFloor < 0);
        if (mobileSheetTitle != null)
        {
            mobileSheetTitle.text = pickingStartNow
                ? (state.IsEnglish ? "Choose Start" : "选择出发地")
                : (state.IsEnglish ? "Choose Destination" : "选择目的地");
        }
        if (roomSheetWrap != null) roomSheetWrap.style.display = DrawerOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (pickModeBanner != null) pickModeBanner.style.display = IsPickingStart ? DisplayStyle.Flex : DisplayStyle.None;
        bool mobileIdle = isPortraitLayout && !state.HasRoute && !IsPickingStart && state.StartFloor < 0;
        SetClass(root, "hud--mobile-idle", mobileIdle);
        if (mobilePeekDock != null)
        {
            mobilePeekDock.style.display = DisplayStyle.None;
        }
        if (searchPlaceholder != null && string.IsNullOrEmpty(SearchQuery))
        {
            searchPlaceholder.text = pickingStartNow
                ? (state.IsEnglish ? "Search start: rooms, lifts..." : "搜索出发地：教室、电梯...")
                : (state.HasRoute && !string.IsNullOrEmpty(state.DestinationLabel)
                    ? state.DestinationLabel
                    : (state.IsEnglish ? "Search rooms, WC, lifts..." : "搜索目的地：教室、电梯..."));
        }

        // 工具栏状态
        btnToggleLangLabel.text = state.IsEnglish ? "EN" : "中";
        if (clearBtn != null)
        {
            bool canClear = state.HasRoute || state.StartFloor >= 0;
            clearBtn.SetEnabled(canClear);
            SetClass(clearBtn, "circle-tool-btn--disabled", !canClear);
        }
        UpdateToolsMenuVisuals();

        // 筛选高亮
        for (int i = 0; i < categoryChips.Length; ++i)
        {
            SetClass(categoryChips[i], "chip--active", CategoryFilterIndex == i);
        }
        for (int i = 0; i < towerBtns.Length; ++i)
        {
            SetClass(towerBtns[i], "tower-btn--active", TowerFilterIndex == i);
        }

        // 路线偏好互斥复选框
        if (btnAvoidStairs != null && btnAvoidElevators != null)
        {
            btnAvoidStairs.SetEnabled(!state.AvoidElevators);
            SetClass(btnAvoidStairs, "pref-toggle-btn--checked", state.AvoidStairs);
            SetClass(btnAvoidStairs, "pref-toggle-btn--disabled", state.AvoidElevators);
            SetClass(boxAvoidStairs, "pref-check-box--checked", state.AvoidStairs);
            SetClass(lblAvoidStairs, "pref-label--checked", state.AvoidStairs);

            btnAvoidElevators.SetEnabled(!state.AvoidStairs);
            SetClass(btnAvoidElevators, "pref-toggle-btn--checked", state.AvoidElevators);
            SetClass(btnAvoidElevators, "pref-toggle-btn--disabled", state.AvoidStairs);
            SetClass(boxAvoidElevators, "pref-check-box--checked", state.AvoidElevators);
            SetClass(lblAvoidElevators, "pref-label--checked", state.AvoidElevators);
        }

        // 列表按需重建
        string q = (SearchQuery ?? string.Empty).Trim();
        if (listDirty ||
            lastListFloor != state.ViewedFloor ||
            lastListTower != TowerFilterIndex ||
            lastListCategory != CategoryFilterIndex ||
            lastListDestIdx != state.ActiveDestIndex ||
            lastListLang != state.IsEnglish ||
            !string.Equals(lastListQuery, q, StringComparison.Ordinal))
        {
            RebuildDestinationList(state, q);
            lastListFloor = state.ViewedFloor;
            lastListTower = TowerFilterIndex;
            lastListCategory = CategoryFilterIndex;
            lastListDestIdx = state.ActiveDestIndex;
            lastListLang = state.IsEnglish;
            lastListQuery = q;
            listDirty = false;
        }

        // 楼层条更新
        foreach (var kv in floorButtons)
        {
            int f = kv.Key;
            bool isActive = f == state.ViewedFloor;
            SetClass(kv.Value, "floor-btn--active", isActive);
            if (floorBtnLabels.TryGetValue(f, out Label lbl))
            {
                SetClass(lbl, "floor-btn-text--active", isActive);
            }
            bool hasStartDot = f == state.StartFloor;
            bool hasDestDot = state.HasRoute && f == state.DestFloor;
            if (floorStartDots.TryGetValue(f, out VisualElement sDot))
            {
                sDot.style.display = hasStartDot
                    ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (floorDestDots.TryGetValue(f, out VisualElement dDot))
            {
                dDot.style.display = hasDestDot
                    ? DisplayStyle.Flex : DisplayStyle.None;
                SetClass(dDot, "floor-dot-dest--below", hasStartDot && hasDestDot);
            }
        }

        // 底部路线卡片
        bool showBottomRoute = state.HasRoute && !(isPortraitLayout && DrawerOpen);
        bottomRouteWrap.style.display = showBottomRoute ? DisplayStyle.Flex : DisplayStyle.None;
        UpdatePortraitDynamicOffsets();
        if (state.HasRoute && (routeChanged || langChanged || stateDirty))
        {
            int etaSec = Mathf.Max(1, Mathf.RoundToInt(state.TotalMeters / 1.35f));
            string distUnit = state.IsEnglish ? " m" : " 米";
            string eta = state.IsEnglish
                ? (etaSec >= 60 ? ("~" + Mathf.Max(1, Mathf.RoundToInt(etaSec / 60.0f)) + " min") : ("~" + etaSec + " s"))
                : (etaSec >= 60 ? ("约 " + Mathf.Max(1, Mathf.RoundToInt(etaSec / 60.0f)) + " 分钟") : ("约 " + etaSec + " 秒"));
            routeTitleLabel.text = state.DestinationLabel + "  ·  " + state.TotalMeters.ToString("0.0", CultureInfo.InvariantCulture) + distUnit + "  ·  " + eta;
            RebuildRouteStepPills(state);
        }

        btnDemoPlay.text = state.IsEnglish
            ? (state.DemoPlaying ? "Pause" : "Start Demo")
            : (state.DemoPlaying ? "暂停演示" : "开始演示");
        btnSpeed.text = state.SpeedMultiplier.ToString("0.#", CultureInfo.InvariantCulture) + "×";

        lastState = state;
        stateDirty = false;
    }

    void ApplyLanguageStrings(bool en)
    {
        if (brandTitleLabel != null) brandTitleLabel.text = en ? "Building E Nav" : "E栋导航";
        if (pickModeLabel != null)
        {
            bool mobileUi = IsTouchDevice;
            pickModeLabel.text = mobileUi
                ? (en ? "Tap map or list to pick start" : "点击地图或列表选择出发地")
                : (en ? "Pick start (or click map)" : "选择出发地（点列表或点地图）");
        }
        string[] quickZh = { "教室", "卫生间", "电梯", "楼梯", "开水房" };
        string[] quickEn = { "Rooms", "WC", "Lifts", "Stairs", "Water" };
        for (int i = 0; i < mobileQuickLabels.Length; ++i)
        {
            if (mobileQuickLabels[i] != null) mobileQuickLabels[i].text = en ? quickEn[i] : quickZh[i];
        }

        string[] catsZh = { "全部", "教室", "卫生间", "电梯", "楼梯", "开水房" };
        string[] catsEn = { "All", "Rooms", "WC", "Lifts", "Stairs", "Water" };
        for (int i = 0; i < categoryChips.Length; ++i)
        {
            if (categoryChips[i] != null) categoryChips[i].text = en ? catsEn[i] : catsZh[i];
        }

        string[] towersZh = { "全部楼栋", "南栋", "北栋" };
        string[] towersEn = { "All Wings", "South", "North" };
        for (int i = 0; i < towerBtns.Length; ++i)
        {
            if (towerBtns[i] != null) towerBtns[i].text = en ? towersEn[i] : towersZh[i];
        }
        if (lblAvoidStairs != null) lblAvoidStairs.text = en ? "Avoid Stairs" : "不走楼梯";
        if (lblAvoidElevators != null) lblAvoidElevators.text = en ? "Avoid Lifts" : "不走电梯";
        if (compassBtn != null) compassBtn.tooltip = en ? "Compass (North / default tilt)" : "正北方向（点击归北/默认倾角）";
        if (toolsMenuBtn != null) toolsMenuBtn.tooltip = en ? "More tools" : "展开/收起工具菜单";
        if (btnToggleLang != null) btnToggleLang.tooltip = en ? "Switch Language" : "切换中英文";
        if (clearBtn != null) clearBtn.tooltip = en ? "Clear start & destination" : "清除起点和终点";
        if (helpBtn != null) helpBtn.tooltip = en ? "Controls" : "操作指南";
    }

    public void UpdateAnnotations(Camera cam, float camYawDeg, float dt, NavGuidanceVisuals visuals)
    {
        if (toastTimer > 0.0f)
        {
            toastTimer -= dt;
            if (toastTimer <= 0.0f && toastLabel != null)
            {
                toastLabel.style.display = DisplayStyle.None;
            }
        }

        if (compassNeedle != null)
        {
            compassNeedle.style.rotate = new StyleRotate(new Rotate(-camYawDeg));
        }

        if (root == null || root.panel == null || cam == null || mapLabelsLayer == null) return;

        UpdateResponsiveLayout();
        UpdatePortraitDynamicOffsets();

        float panelW = root.resolvedStyle.width;
        float panelH = root.resolvedStyle.height;
        if (float.IsNaN(panelW) || panelW <= 1.0f || float.IsNaN(panelH) || panelH <= 1.0f) return;

        placedLabelRects.Clear();

        // 1. 目的地红色水滴钉（最高优先级）
        bool hasDestPin = false;
        Rect destPinRect = default;
        if (visuals != null && visuals.HasDest && visuals.DestFloor == lastState.ViewedFloor)
        {
            if (TryProjectToPanel(cam, visuals.DestPosition + Vector3.up * 0.4f, panelW, panelH, out Vector2 pt))
            {
                destPin.style.display = DisplayStyle.Flex;
                destPin.style.left = pt.x - 19.0f;
                destPin.style.top = pt.y - 45.0f;
                destPinRect = new Rect(pt.x - 21.0f, pt.y - 47.0f, 42.0f, 50.0f);
                hasDestPin = true;
                placedLabelRects.Add(destPinRect);
            }
            else
            {
                destPin.style.display = DisplayStyle.None;
            }
        }
        else
        {
            destPin.style.display = DisplayStyle.None;
        }

        // 2. 起点不显示悬浮文字标签，由地面双层波纹环直接标示
        if (startPill != null)
        {
            startPill.style.display = DisplayStyle.None;
        }

        // 3. 跨层换乘提示胶囊（乘电梯至 NF / 走楼梯至 NF）
        int transitUsed = 0;
        if (visuals != null && visuals.ActiveFloorTransits != null)
        {
            var transits = visuals.ActiveFloorTransits;
            for (int i = 0; i < transits.Count; ++i)
            {
                var tm = transits[i];
                if (!TryProjectToPanel(cam, tm.WorldPos + Vector3.up * 0.3f, panelW, panelH, out Vector2 pt)) continue;
                Label pill = GetOrCreateTransitPill(transitUsed++);
                string verb;
                if (lastState.IsEnglish)
                {
                    verb = tm.FromFloor == lastState.ViewedFloor
                        ? (tm.IsElevator ? "Lift to " + tm.ToFloor + "F" : "Stairs to " + tm.ToFloor + "F")
                        : ("From " + tm.FromFloor + "F");
                }
                else
                {
                    verb = tm.FromFloor == lastState.ViewedFloor
                        ? (tm.IsElevator ? "乘电梯至 " + tm.ToFloor + "F" : "走楼梯至 " + tm.ToFloor + "F")
                        : ("自 " + tm.FromFloor + "F 抵达");
                }
                pill.text = verb;
                pill.style.display = DisplayStyle.Flex;
                float w = verb.Length * (lastState.IsEnglish ? 7.5f : 11.5f) + 22.0f;
                pill.style.left = pt.x - w * 0.5f;
                pill.style.top = pt.y - 34.0f;
                placedLabelRects.Add(new Rect(pt.x - w * 0.5f - 4.0f, pt.y - 36.0f, w + 8.0f, 26.0f));
            }
        }
        for (int i = transitUsed; i < transitPool.Count; ++i)
        {
            transitPool[i].style.display = DisplayStyle.None;
        }

        // 4. 房间号 & 设施标签（防重叠优先级：选中目的地 > 教室房号 > 设施）
        int roomUsed = 0;
        int facUsed = 0;
        // 按每面板像素对应的世界米数划分三级缩放 LOD（PC 横屏与手机竖屏统一尺度）
        float worldPerPanelPx = (cam.orthographicSize * 2.0f) / Mathf.Max(panelH, 1.0f);
        int lodLevel = worldPerPanelPx >= 0.095f ? 1 : (worldPerPanelPx >= 0.058f ? 2 : 3);
        bool facilityFilterActive = CategoryFilterIndex >= 2;
        bool dimNonDestRooms = lastState.HasRoute || facilityFilterActive;

        float leftCardRight = isPortraitLayout ? panelW : 294.0f;
        bool mobileIdleBar = isPortraitLayout && !lastState.HasRoute && !IsPickingStart && lastState.StartFloor < 0;
        float topSafeY = isPortraitLayout ? (safeTopPanel + (mobileIdleBar ? 66.0f : 114.0f)) : 32.0f;
        float topCollapsedBottom = safeTopPanel + (isPortraitLayout ? (mobileIdleBar ? 66.0f : 114.0f) : 142.0f);
        float topExpandedBottom = isPortraitLayout ? topCollapsedBottom : panelH;
        float bottomSafeY = isPortraitLayout
            ? (DrawerOpen ? (panelH * 0.40f) : (lastState.HasRoute ? (panelH - safeBottomPanel - 216.0f) : (panelH - safeBottomPanel - 66.0f)))
            : (panelH - 80.0f);
        float rightSafeX = panelW - (isPortraitLayout ? 60.0f : 72.0f);

        // 先放选中目的地教室标签（与终点红色图钉自动避让，避免叠字）
        if (lastState.HasRoute && lastState.ActiveDestIndex >= 0 && lastState.ActiveDestIndex < cachedItems.Count)
        {
            DestinationItem destItem = cachedItems[lastState.ActiveDestIndex];
            if (destItem.Floor == lastState.ViewedFloor && destItem.Category == 1 &&
                TryProjectToPanel(cam, destItem.WorldPos, panelW, panelH, out Vector2 pt) &&
                !(DrawerOpen ? (pt.x < leftCardRight && pt.y < topExpandedBottom) : (pt.x < leftCardRight && pt.y < topCollapsedBottom)) &&
                pt.x < rightSafeX && pt.y >= topSafeY && pt.y <= bottomSafeY)
            {
                string destLbl = lastState.IsEnglish ? destItem.MapLabelEn : destItem.MapLabelZh;
                float fontSize = 14.0f;
                float w = EstimateLabelWidth(destLbl, fontSize) + 8.0f;
                float h = 22.0f;
                Rect r = new Rect(pt.x - w * 0.5f, pt.y - h * 0.5f, w, h);
                bool canShowDestLbl = true;

                if (hasDestPin && r.Overlaps(destPinRect))
                {
                    Rect below = new Rect(pt.x - w * 0.5f, destPinRect.yMax + 3.0f, w, h);
                    Rect above = new Rect(pt.x - w * 0.5f, destPinRect.yMin - h - 3.0f, w, h);
                    if (below.yMax <= bottomSafeY && !below.Overlaps(destPinRect))
                    {
                        r = below;
                    }
                    else if (above.yMin >= topSafeY && !above.Overlaps(destPinRect))
                    {
                        r = above;
                    }
                    else
                    {
                        canShowDestLbl = false;
                    }
                }

                if (canShowDestLbl)
                {
                    Button btn = GetOrCreateRoomButton(roomUsed++);
                    btn.text = destLbl;
                    btn.userData = destItem.Index;
                    SetClass(btn, "map-room-btn--dest", true);
                    SetClass(btn, "map-room-btn--dimmed", false);
                    btn.style.fontSize = fontSize;
                    btn.style.width = w;
                    btn.style.height = h;
                    btn.style.display = DisplayStyle.Flex;
                    btn.style.left = r.x;
                    btn.style.top = r.y;
                    placedLabelRects.Add(new Rect(r.x - 4.0f, r.y - 3.0f, r.width + 8.0f, r.height + 6.0f));
                }
            }
        }

        // 再放其余教室（按面积优先顺序 + 三级缩放 LOD 动态控制密度与呼吸留白）
        int maxRooms = lodLevel == 1
            ? (isPortraitLayout ? 7 : 10)
            : (lodLevel == 2 ? (isPortraitLayout ? 16 : 24) : int.MaxValue);
        if (facilityFilterActive && maxRooms < int.MaxValue) maxRooms = Mathf.Max(4, maxRooms / 2);

        float roomPadX = lodLevel == 1 ? 28.0f : (lodLevel == 2 ? 12.0f : 3.0f);
        float roomPadY = lodLevel == 1 ? 20.0f : (lodLevel == 2 ? 9.0f : 2.0f);
        if (lastState.HasRoute && lodLevel < 3) { roomPadX += 8.0f; roomPadY += 6.0f; }
        float minAreaForLod = lodLevel == 1 ? 24.0f : 0.0f;

        int shownNormalRooms = 0;
        for (int oi = 0; oi < roomOrderByArea.Count; ++oi)
        {
            if (shownNormalRooms >= maxRooms) break;
            DestinationItem item = cachedItems[roomOrderByArea[oi]];
            if (item.Floor != lastState.ViewedFloor || item.Category != 1) continue;
            if (lastState.HasRoute && item.Index == lastState.ActiveDestIndex) continue;
            float area = item.WorldSizeXZ.x * item.WorldSizeXZ.y;
            if (minAreaForLod > 0.0f && area > 0.1f && area < minAreaForLod) continue;
            if (!TryProjectToPanel(cam, item.WorldPos, panelW, panelH, out Vector2 pt)) continue;
            if ((DrawerOpen ? (pt.x < leftCardRight && pt.y < topExpandedBottom) : (pt.x < leftCardRight && pt.y < topCollapsedBottom)) ||
                pt.x > rightSafeX || pt.y < topSafeY || pt.y > bottomSafeY) continue;

            string roomLbl = lastState.IsEnglish ? item.MapLabelEn : item.MapLabelZh;
            if (!TryFitRoomLabelToBounds(cam, item, roomLbl, panelW, panelH, pt,
                out Vector2 labelCenter, out float fontSize, out float w, out float h))
            {
                continue;
            }

            Rect r = new Rect(labelCenter.x - w * 0.5f, labelCenter.y - h * 0.5f, w, h);
            Rect paddedR = new Rect(r.x - roomPadX, r.y - roomPadY, r.width + roomPadX * 2.0f, r.height + roomPadY * 2.0f);
            if (OverlapsPlaced(paddedR)) continue;

            Button btn = GetOrCreateRoomButton(roomUsed++);
            ++shownNormalRooms;
            btn.text = roomLbl;
            btn.userData = item.Index;
            SetClass(btn, "map-room-btn--dest", false);
            SetClass(btn, "map-room-btn--dimmed", dimNonDestRooms);
            btn.style.fontSize = fontSize;
            btn.style.width = w;
            btn.style.height = h;
            btn.style.display = DisplayStyle.Flex;
            btn.style.left = r.x;
            btn.style.top = r.y;
            placedLabelRects.Add(paddedR);
        }

        // 最后放设施（L1 总览态仅保留卫生间纯图标圆标，电梯已有 3D 建模；放大或点选分类筛选时展示完整胶囊）
        float facPadX = lodLevel == 1 ? 18.0f : (lodLevel == 2 ? 10.0f : 6.0f);
        float facPadY = lodLevel == 1 ? 14.0f : (lodLevel == 2 ? 8.0f : 5.0f);
        for (int i = 0; i < cachedItems.Count; ++i)
        {
            DestinationItem item = cachedItems[i];
            if (item.Floor != lastState.ViewedFloor || item.Category == 1) continue;
            bool matchesFilter = facilityFilterActive && item.Category == CategoryFilterIndex;
            if (facilityFilterActive && !matchesFilter) continue;
            if (lodLevel == 1 && !matchesFilter && item.Category != 2) continue;
            if (!TryProjectToPanel(cam, item.WorldPos, panelW, panelH, out Vector2 pt)) continue;
            if ((DrawerOpen ? (pt.x < leftCardRight && pt.y < topExpandedBottom) : (pt.x < leftCardRight && pt.y < topCollapsedBottom)) ||
                pt.x > rightSafeX || pt.y < topSafeY || pt.y > bottomSafeY) continue;

            string facLbl = lastState.IsEnglish ? item.MapLabelEn : item.MapLabelZh;
            bool iconOnly = lodLevel == 1 && !matchesFilter;
            float w = iconOnly ? 24.0f : Mathf.Max(66.0f, facLbl.Length * 9.0f + 26.0f);
            Rect r = new Rect(pt.x - w * 0.5f, pt.y - 12.0f, w, 24.0f);
            Rect paddedF = new Rect(r.x - facPadX, r.y - facPadY, r.width + facPadX * 2.0f, r.height + facPadY * 2.0f);
            if (OverlapsPlaced(paddedF)) continue;

            Button pill = GetOrCreateFacilityButton(facUsed++);
            pill.userData = item.Index;
            SetClass(pill, "map-facility-pill--icon-only", iconOnly);
            VisualElement iconEl = pill.Q("fac-icon");
            Label textEl = pill.Q<Label>("fac-text");
            if (iconEl != null)
            {
                iconEl.style.backgroundImage = new StyleBackground(
                    item.Category == 2 ? texRestroom :
                    item.Category == 3 ? texElevator :
                    item.Category == 5 ? texWater : texStair);
            }
            if (textEl != null)
            {
                textEl.text = facLbl;
            }
            pill.style.display = DisplayStyle.Flex;
            pill.style.left = r.x;
            pill.style.top = r.y;
            placedLabelRects.Add(paddedF);
        }

        for (int i = roomUsed; i < roomPool.Count; ++i) roomPool[i].style.display = DisplayStyle.None;
        for (int i = facUsed; i < facilityPool.Count; ++i) facilityPool[i].style.display = DisplayStyle.None;
    }

    public bool IsPointerOverUi(Vector2 mouseScreenPos)
    {
        if (root == null || root.panel == null) return false;
        Vector2 screenTopLeft = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
        Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, screenTopLeft);
        return root.panel.Pick(panelPos) != null;
    }

    public bool IsPointerOverCard(Vector2 mouseScreenPos)
    {
        if (root == null || root.panel == null) return false;
        Vector2 screenTopLeft = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
        Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, screenTopLeft);
        VisualElement picked = root.panel.Pick(panelPos);
        if (picked == null) return false;
        VisualElement ve = picked;
        while (ve != null)
        {
            if (ve == mapLabelsLayer) return false;
            ve = ve.parent;
        }
        return true;
    }

    public void Dispose()
    {
        if (uiDocObj != null)
        {
            UnityEngine.Object.Destroy(uiDocObj);
            uiDocObj = null;
        }
        for (int i = 0; i < ownedAssets.Count; ++i)
        {
            if (ownedAssets[i] != null) UnityEngine.Object.Destroy(ownedAssets[i]);
        }
        ownedAssets.Clear();

        for (int i = 0; i < ownedTextures.Count; ++i)
        {
            if (ownedTextures[i] != null) UnityEngine.Object.Destroy(ownedTextures[i]);
        }
        ownedTextures.Clear();
    }

    void ApplyChineseFont()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        ApplyBundledFont(false);
        return;
#else
        // PC 端严格沿用原版 Microsoft YaHei UI 顺序，避免被其他系统字体抢占
        if (!Application.isMobilePlatform)
        {
            Font pcFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" },
                16);
            if (pcFont == null) return;
            ownedAssets.Add(pcFont);

            try
            {
                FontAsset sdf = FontAsset.CreateFontAsset(pcFont);
                if (sdf != null)
                {
                    ownedAssets.Add(sdf);
                    root.style.unityFontDefinition = FontDefinition.FromSDFFont(sdf);
                    return;
                }
            }
            catch
            {
                // 兜底走动态字体
            }

            root.style.unityFontDefinition = FontDefinition.FromFont(pcFont);
            return;
        }

        // 移动端优先用内置 NavWebFont（避免部分安卓 ROM 命中锁屏/纯数字系统字体），并挂接经校验的系统全字库作为回退
        if (ApplyBundledFont(true)) return;

        FontAsset osFallback = CreateVerifiedMobileOsFontAsset();
        if (osFallback != null)
        {
            root.style.unityFontDefinition = FontDefinition.FromSDFFont(osFallback);
        }
#endif
    }

    bool ApplyBundledFont(bool attachMobileOsFallback)
    {
        Font bundledFont = Resources.Load<Font>("UI/NavWebFont");
        if (bundledFont != null)
        {
            try
            {
                FontAsset sdf = FontAsset.CreateFontAsset(bundledFont);
                if (sdf != null)
                {
                    ownedAssets.Add(sdf);
                    if (attachMobileOsFallback)
                    {
                        FontAsset osFallback = CreateVerifiedMobileOsFontAsset();
                        if (osFallback != null)
                        {
                            if (sdf.fallbackFontAssetTable == null)
                                sdf.fallbackFontAssetTable = new List<FontAsset>();
                            sdf.fallbackFontAssetTable.Add(osFallback);
                        }
                    }
                    root.style.unityFontDefinition = FontDefinition.FromSDFFont(sdf);
                    return true;
                }
            }
            catch
            {
                // 兜底动态字体
            }
            root.style.unityFontDefinition = FontDefinition.FromFont(bundledFont);
            return true;
        }

        FontAsset bundledSdf = Resources.Load<FontAsset>("UI/NavWebFont");
        if (bundledSdf != null)
        {
            root.style.unityFontDefinition = FontDefinition.FromSDFFont(bundledSdf);
            return true;
        }
        return false;
    }

    FontAsset CreateVerifiedMobileOsFontAsset()
    {
        List<string> candidates = new List<string>
        {
            "Noto Sans CJK SC",
            "NotoSansCJK-Regular",
            "Source Han Sans CN",
            "HarmonyOS Sans SC",
            "PingFang SC",
            "Droid Sans Fallback",
            "MiSans",
        };

        try
        {
            string[] installed = Font.GetOSInstalledFontNames();
            if (installed != null)
            {
                for (int i = 0; i < installed.Length; ++i)
                {
                    string n = installed[i];
                    if (string.IsNullOrEmpty(n)) continue;
                    // 跳过时钟/纯数字/符号/表情/锁屏等残缺字体
                    if (n.IndexOf("Clock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Number", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Digit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Time", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Lock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Emoji", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Symbol", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Math", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    if (n.IndexOf("CJK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Han", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("MiSans", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Harmony", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Fallback", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (!candidates.Contains(n)) candidates.Add(n);
                    }
                }
            }
        }
        catch
        {
            // 忽略枚举异常，走默认候选列表
        }

        for (int i = 0; i < candidates.Count; ++i)
        {
            Font osFont = null;
            FontAsset sdf = null;
            try
            {
                osFont = Font.CreateDynamicFontFromOSFont(candidates[i], 16);
                if (osFont == null) continue;
                sdf = FontAsset.CreateFontAsset(osFont);
                if (sdf != null &&
                    sdf.HasCharacter('栋', true, true) &&
                    sdf.HasCharacter('教', true, true) &&
                    sdf.HasCharacter('A', true, true) &&
                    sdf.HasCharacter('1', true, true))
                {
                    ownedAssets.Add(osFont);
                    ownedAssets.Add(sdf);
                    return sdf;
                }
            }
            catch
            {
                // 忽略单个系统字体异常，继续尝试下一个
            }

            if (sdf != null) UnityEngine.Object.Destroy(sdf);
            if (osFont != null) UnityEngine.Object.Destroy(osFont);
        }
        return null;
    }

    void UpdateResponsiveLayout()
    {
        int sw = Screen.width;
        int sh = Screen.height;
        Rect sa = Screen.safeArea;
        if (sw <= 0 || sh <= 0) return;
        float curPanelW = root.resolvedStyle.width;
        float curPanelH = root.resolvedStyle.height;
        if (sw == lastScreenW && sh == lastScreenH && sa == lastSafeArea &&
            Mathf.Abs(curPanelW - lastPanelW) < 1.0f && Mathf.Abs(curPanelH - lastPanelH) < 1.0f) return;

        lastScreenW = sw;
        lastScreenH = sh;
        lastPanelW = curPanelW;
        lastPanelH = curPanelH;
        lastSafeArea = sa;

        bool prevPortrait = isPortraitLayout;
        isPortraitLayout = sh > sw;
        if (prevPortrait != isPortraitLayout)
        {
            if (isPortraitLayout) TowerFilterIndex = 0;
            listDirty = true;
            stateDirty = true;
        }
        if (panelSettings != null)
        {
            if (isPortraitLayout)
            {
                panelSettings.referenceResolution = new Vector2Int(420, 910);
                panelSettings.match = 0.0f;
            }
            else
            {
                panelSettings.referenceResolution = new Vector2Int(1440, 900);
                panelSettings.match = 0.5f;
            }
        }

        SetClass(root, "hud--portrait", isPortraitLayout);

        float panelW = root.resolvedStyle.width;
        float panelH = root.resolvedStyle.height;
        if (float.IsNaN(panelW) || panelW <= 1.0f) panelW = isPortraitLayout ? 420.0f : 1440.0f;
        if (float.IsNaN(panelH) || panelH <= 1.0f) panelH = isPortraitLayout ? 910.0f : 900.0f;

        float sx = panelW / sw;
        float sy = panelH / sh;
        float padLeft = Mathf.Max(0.0f, sa.xMin) * sx;
        float padRight = Mathf.Max(0.0f, sw - sa.xMax) * sx;
        float padTop = Mathf.Max(0.0f, sh - sa.yMax) * sy;
        float padBottom = Mathf.Max(0.0f, sa.yMin) * sy;
        safeTopPanel = padTop;
        safeBottomPanel = padBottom;

        // 竖屏下将选房抽屉挂到底部，横屏/PC 维持原位不动
        if (roomSheetWrap != null)
        {
            VisualElement desiredParent = isPortraitLayout ? root : leftColumnStack;
            if (desiredParent != null && roomSheetWrap.parent != desiredParent)
            {
                desiredParent.Add(roomSheetWrap);
                toastLabel?.BringToFront();
            }
        }

        // 竖屏将“不走楼梯/不走电梯”移入路线卡片，平时抽屉更清爽；横屏/PC 维持原位
        if (prefRow != null)
        {
            if (isPortraitLayout)
            {
                if (bottomCard != null && prefRow.parent != bottomCard)
                {
                    int actionsIdx = routeActionsRow != null ? bottomCard.IndexOf(routeActionsRow) : -1;
                    if (actionsIdx >= 0) bottomCard.Insert(actionsIdx, prefRow);
                    else bottomCard.Add(prefRow);
                }
            }
            else if (roomSheetCard != null && prefRow.parent != roomSheetCard)
            {
                int insertIdx = listSectionLabel != null ? roomSheetCard.IndexOf(listSectionLabel) : -1;
                if (insertIdx >= 0) roomSheetCard.Insert(insertIdx, prefRow);
                else roomSheetCard.Add(prefRow);
            }
        }

        if (isPortraitLayout)
        {
            if (leftColumnStack != null)
            {
                leftColumnStack.style.top = 10.0f + padTop;
                leftColumnStack.style.left = 12.0f + padLeft;
                leftColumnStack.style.right = 12.0f + padRight;
                leftColumnStack.style.width = StyleKeyword.Auto;
            }
            if (topRightTools != null)
            {
                topRightTools.style.right = 12.0f + padRight;
            }
            if (toastLabel != null)
            {
                toastLabel.style.left = 12.0f + padLeft;
                toastLabel.style.maxWidth = Mathf.Max(140.0f, panelW - 12.0f - padLeft - 104.0f - padRight);
            }
            if (roomSheetCard != null)
            {
                roomSheetCard.style.maxHeight = Mathf.Clamp(panelH * 0.60f, 260.0f, 560.0f);
                roomSheetCard.style.paddingBottom = 14.0f + padBottom;
            }
            if (bottomRouteWrap != null)
            {
                bottomRouteWrap.style.left = 0.0f;
                bottomRouteWrap.style.right = 0.0f;
                bottomRouteWrap.style.bottom = 0.0f;
            }
            if (bottomCard != null)
            {
                bottomCard.style.paddingBottom = 14.0f + padBottom;
            }
            if (mobilePeekDock != null)
            {
                mobilePeekDock.style.paddingBottom = 12.0f + padBottom;
            }
            UpdatePortraitDynamicOffsets();
        }
        else
        {
            float baseMargin = 14.0f;
            if (leftColumnStack != null)
            {
                leftColumnStack.style.top = baseMargin + padTop;
                leftColumnStack.style.left = baseMargin + padLeft;
                leftColumnStack.style.right = StyleKeyword.Auto;
                leftColumnStack.style.width = 268.0f;
            }
            if (topRightTools != null)
            {
                topRightTools.style.top = baseMargin + padTop;
                topRightTools.style.right = baseMargin + padRight;
            }
            if (floorRailWrap != null)
            {
                floorRailWrap.style.display = DisplayStyle.Flex;
                floorRailWrap.style.top = (toolsMenuExpanded ? 202.0f : 64.0f) + padTop;
                floorRailWrap.style.right = baseMargin + padRight;
                floorRailWrap.style.left = StyleKeyword.Auto;
                floorRailWrap.style.bottom = StyleKeyword.Auto;
            }
            if (bottomRouteWrap != null)
            {
                bottomRouteWrap.style.left = StyleKeyword.Auto;
                bottomRouteWrap.style.right = StyleKeyword.Auto;
                bottomRouteWrap.style.bottom = baseMargin + padBottom;
            }
            if (bottomCard != null)
            {
                bottomCard.style.paddingBottom = StyleKeyword.Null;
            }
            if (toastLabel != null)
            {
                toastLabel.style.top = 16.0f + padTop;
                toastLabel.style.left = StyleKeyword.Null;
                toastLabel.style.maxWidth = StyleKeyword.Null;
            }
            if (roomSheetCard != null)
            {
                float maxSheetH = Mathf.Clamp(panelH - padTop - padBottom - 190.0f, 170.0f, 410.0f);
                roomSheetCard.style.maxHeight = maxSheetH;
                roomSheetCard.style.paddingBottom = StyleKeyword.Null;
            }
        }
    }

    void UpdateToolsMenuVisuals()
    {
        if (topRightToolsDrawer != null)
        {
            topRightToolsDrawer.style.display = toolsMenuExpanded ? DisplayStyle.Flex : DisplayStyle.None;
        }
        if (toolsMenuBtn != null)
        {
            SetClass(toolsMenuBtn, "circle-tool-btn--active", toolsMenuExpanded);
        }
        if (toolsMenuIcon != null)
        {
            toolsMenuIcon.style.backgroundImage = new StyleBackground(toolsMenuExpanded ? texGearActive : texGear);
        }
        if (!isPortraitLayout && floorRailWrap != null)
        {
            floorRailWrap.style.top = (toolsMenuExpanded ? 202.0f : 64.0f) + safeTopPanel;
        }
    }

    void UpdatePortraitDynamicOffsets()
    {
        if (!isPortraitLayout) return;
        float baseMargin = 12.0f;
        bool idle = !lastState.HasRoute && !IsPickingStart && lastState.StartFloor < 0;

        if (topRightTools != null)
        {
            topRightTools.style.top = safeTopPanel + (idle ? 68.0f : 112.0f);
        }
        if (toastLabel != null)
        {
            toastLabel.style.top = safeTopPanel + (idle ? 68.0f : 112.0f);
        }
        if (floorRailWrap != null)
        {
            if (DrawerOpen)
            {
                floorRailWrap.style.display = DisplayStyle.None;
            }
            else
            {
                floorRailWrap.style.display = DisplayStyle.Flex;
                floorRailWrap.style.top = StyleKeyword.Auto;
                floorRailWrap.style.left = baseMargin;
                floorRailWrap.style.right = baseMargin;
                float dockOffset;
                if (lastState.HasRoute)
                {
                    float cardH = bottomCard != null ? bottomCard.resolvedStyle.height : float.NaN;
                    if (float.IsNaN(cardH) || cardH < 80.0f) cardH = lastRouteCardH > 80.0f ? lastRouteCardH : 168.0f;
                    else lastRouteCardH = cardH;
                    dockOffset = cardH + 10.0f;
                }
                else
                {
                    dockOffset = safeBottomPanel + 12.0f;
                }
                floorRailWrap.style.bottom = dockOffset;
            }
        }
    }

    void BuildVisualTree()
    {
        root.name = "hud-root";

        // 0. 地图投影浮标层（置于所有卡片之下）
        mapLabelsLayer = new VisualElement();
        mapLabelsLayer.name = "map-labels-layer";
        mapLabelsLayer.pickingMode = PickingMode.Ignore;
        root.Add(mapLabelsLayer);

        startPill = new VisualElement();
        startPill.AddToClassList("map-start-pill");
        startPill.pickingMode = PickingMode.Ignore;
        startPill.style.display = DisplayStyle.None;
        VisualElement startDot = new VisualElement();
        startDot.AddToClassList("map-start-dot");
        startDot.pickingMode = PickingMode.Ignore;
        startPillText = new Label("起点 · 当前位置");
        startPillText.AddToClassList("map-start-text");
        startPillText.pickingMode = PickingMode.Ignore;
        startPill.Add(startDot);
        startPill.Add(startPillText);
        mapLabelsLayer.Add(startPill);

        destPin = new VisualElement();
        destPin.AddToClassList("map-dest-pin");
        destPin.pickingMode = PickingMode.Ignore;
        destPin.style.backgroundImage = new StyleBackground(texDestPin);
        destPin.style.display = DisplayStyle.None;
        mapLabelsLayer.Add(destPin);

        // 1. 顶部居中状态微提示
        toastLabel = new Label();
        toastLabel.name = "status-toast";
        toastLabel.pickingMode = PickingMode.Ignore;
        toastLabel.style.display = DisplayStyle.None;
        root.Add(toastLabel);

        // 2. 左侧方案 B 双层分离液态玻璃：顶部精简起终点胶囊 + 下方按需弹出房间卡
        leftColumnStack = new VisualElement();
        leftColumnStack.name = "left-column-stack";
        leftColumnStack.pickingMode = PickingMode.Ignore;
        root.Add(leftColumnStack);

        leftTopWrap = CreateShadowWrap("shadow-top-wrap", texCardShadow);
        leftTopCard = new VisualElement();
        leftTopCard.name = "left-top-card";
        leftTopCard.AddToClassList("floating-card");
        leftTopWrap.Add(leftTopCard);
        leftColumnStack.Add(leftTopWrap);

        VisualElement header = new VisualElement();
        header.name = "left-top-header";
        VisualElement titleRow = new VisualElement();
        titleRow.AddToClassList("brand-title-row");
        brandTitleLabel = new Label("E栋导航");
        brandTitleLabel.AddToClassList("brand-title");
        brandSubLabel = new Label("1F");
        brandSubLabel.AddToClassList("brand-floor-pill");
        titleRow.Add(brandTitleLabel);
        titleRow.Add(brandSubLabel);
        header.Add(titleRow);

        toggleSheetBtn = new Button(() =>
        {
            DrawerOpen = !DrawerOpen;
            if (!DrawerOpen) IsPickingStart = false;
            stateDirty = true;
        });
        toggleSheetBtn.tooltip = "展开/收起房间卡片 (F)";
        toggleSheetBtn.focusable = false;
        toggleSheetBtn.AddToClassList("icon-btn-sm");
        toggleSheetIcon = new VisualElement();
        toggleSheetIcon.AddToClassList("icon-glyph-14");
        toggleSheetIcon.pickingMode = PickingMode.Ignore;
        toggleSheetIcon.style.backgroundImage = new StyleBackground(texChevronDown);
        toggleSheetBtn.Add(toggleSheetIcon);
        header.Add(toggleSheetBtn);
        leftTopCard.Add(header);

        // 双槽起终点区 + 一键互换
        VisualElement slotsBox = new VisualElement();
        slotsBox.AddToClassList("route-slots-box");

        VisualElement trackCol = new VisualElement();
        trackCol.AddToClassList("slot-track");
        trackCol.pickingMode = PickingMode.Ignore;
        VisualElement dotStart = new VisualElement();
        dotStart.AddToClassList("slot-dot");
        dotStart.AddToClassList("slot-dot--start");
        VisualElement slotLine = new VisualElement();
        slotLine.AddToClassList("slot-line");
        VisualElement dotDest = new VisualElement();
        dotDest.AddToClassList("slot-dot");
        dotDest.AddToClassList("slot-dot--dest");
        trackCol.Add(dotStart);
        trackCol.Add(slotLine);
        trackCol.Add(dotDest);
        slotsBox.Add(trackCol);

        VisualElement inputsCol = new VisualElement();
        inputsCol.AddToClassList("slot-inputs-col");

        btnStartSlot = new Button(() =>
        {
            IsPickingStart = !IsPickingStart;
            if (IsPickingStart) DrawerOpen = true;
            stateDirty = true;
        });
        btnStartSlot.AddToClassList("slot-btn-start");
        btnStartSlot.focusable = false;
        btnStartSlot.tooltip = "点击更换出发地（可在列表选房或点地图）";
        startSlotLabel = new Label("1F 当前位置");
        startSlotLabel.AddToClassList("slot-start-text");
        startSlotLabel.pickingMode = PickingMode.Ignore;
        btnStartSlot.Add(startSlotLabel);
        inputsCol.Add(btnStartSlot);

        VisualElement slotDiv = new VisualElement();
        slotDiv.AddToClassList("slot-divider");
        slotDiv.pickingMode = PickingMode.Ignore;
        inputsCol.Add(slotDiv);

        // 搜索目的地输入框
        searchBox = new VisualElement();
        searchBox.name = "search-box";
        VisualElement sIcon = new VisualElement();
        sIcon.AddToClassList("search-icon");
        sIcon.pickingMode = PickingMode.Ignore;
        sIcon.style.backgroundImage = new StyleBackground(texSearch);
        searchBox.Add(sIcon);

        VisualElement inputWrap = new VisualElement();
        inputWrap.AddToClassList("search-input-wrap");
        searchPlaceholder = new Label("搜索目的地：教室、电梯...");
        searchPlaceholder.name = "search-placeholder";
        searchPlaceholder.pickingMode = PickingMode.Ignore;

        searchField = new TextField();
        searchField.AddToClassList("search-field");
        searchField.RegisterValueChangedCallback(evt =>
        {
            SearchQuery = evt.newValue ?? string.Empty;
            bool empty = string.IsNullOrEmpty(SearchQuery);
            searchPlaceholder.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            searchClearBtn.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            if (!empty && !DrawerOpen)
            {
                DrawerOpen = true;
                stateDirty = true;
            }
            listDirty = true;
        });
        searchField.RegisterCallback<FocusInEvent>(_ =>
        {
            SetClass(searchBox, "search-box--focused", true);
            if (!DrawerOpen)
            {
                DrawerOpen = true;
                stateDirty = true;
            }
        });
        searchField.RegisterCallback<FocusOutEvent>(_ => SetClass(searchBox, "search-box--focused", false));
        searchField.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode == KeyCode.Escape)
            {
                searchField.Blur();
            }
        });
        inputWrap.Add(searchPlaceholder);
        inputWrap.Add(searchField);
        searchBox.Add(inputWrap);

        searchClearBtn = new Button(() =>
        {
            searchField.value = string.Empty;
            SearchQuery = string.Empty;
            searchField.Blur();
            listDirty = true;
        });
        searchClearBtn.name = "search-clear-btn";
        searchClearBtn.text = "×";
        searchClearBtn.focusable = false;
        searchClearBtn.style.display = DisplayStyle.None;
        searchBox.Add(searchClearBtn);

        mobileBrandPill = new Button(() =>
        {
            DrawerOpen = !DrawerOpen;
            if (!DrawerOpen) IsPickingStart = false;
            stateDirty = true;
        });
        mobileBrandPill.name = "mobile-brand-pill";
        mobileBrandPill.text = "E栋 1F";
        mobileBrandPill.focusable = false;
        searchBox.Add(mobileBrandPill);

        inputsCol.Add(searchBox);
        slotsBox.Add(inputsCol);

        btnSwap = new Button(() => cachedActions.OnSwapEndpoints?.Invoke());
        btnSwap.tooltip = "互换起点与目的地";
        btnSwap.focusable = false;
        btnSwap.AddToClassList("swap-btn");
        swapIcon = new VisualElement();
        swapIcon.AddToClassList("icon-glyph-14");
        swapIcon.pickingMode = PickingMode.Ignore;
        swapIcon.style.backgroundImage = new StyleBackground(texSwap);
        btnSwap.Add(swapIcon);
        slotsBox.Add(btnSwap);

        mobileRouteToggleBtn = new Button(() =>
        {
            DrawerOpen = !DrawerOpen;
            if (!DrawerOpen) IsPickingStart = false;
            stateDirty = true;
        });
        mobileRouteToggleBtn.name = "mobile-route-toggle-btn";
        mobileRouteToggleBtn.focusable = false;
        mobileRouteToggleIcon = new VisualElement();
        mobileRouteToggleIcon.AddToClassList("icon-glyph-14");
        mobileRouteToggleIcon.pickingMode = PickingMode.Ignore;
        mobileRouteToggleIcon.style.backgroundImage = new StyleBackground(texChevronDown);
        mobileRouteToggleBtn.Add(mobileRouteToggleIcon);
        slotsBox.Add(mobileRouteToggleBtn);

        leftTopCard.Add(slotsBox);

        // 3. 弹出式独立房间选卡（桌面端悬于左侧栏下方，手机竖屏自动切换为底部上拉抽屉）
        roomSheetWrap = CreateShadowWrap("shadow-sheet-wrap", texCardShadow);
        roomSheetWrap.style.display = DisplayStyle.None;
        roomSheetCard = new VisualElement();
        roomSheetCard.name = "room-sheet-card";
        roomSheetCard.AddToClassList("floating-card");
        roomSheetWrap.Add(roomSheetCard);
        leftColumnStack.Add(roomSheetWrap);

        mobileSheetHeader = new VisualElement();
        mobileSheetHeader.name = "mobile-sheet-header";
        VisualElement sheetHandleHit = new VisualElement();
        sheetHandleHit.style.paddingTop = 4;
        sheetHandleHit.style.paddingBottom = 6;
        VisualElement sheetHandle = new VisualElement();
        sheetHandle.AddToClassList("sheet-handle-bar");
        sheetHandle.pickingMode = PickingMode.Ignore;
        sheetHandleHit.Add(sheetHandle);
        sheetHandleHit.RegisterCallback<PointerDownEvent>(evt =>
        {
            sheetDragging = true;
            sheetDragStartY = evt.position.y;
            sheetHandleHit.CapturePointer(evt.pointerId);
        });
        sheetHandleHit.RegisterCallback<PointerUpEvent>(evt =>
        {
            if (sheetHandleHit.HasPointerCapture(evt.pointerId))
            {
                sheetHandleHit.ReleasePointer(evt.pointerId);
            }
            if (!sheetDragging) return;
            sheetDragging = false;
            float dy = evt.position.y - sheetDragStartY;
            if (Mathf.Abs(dy) < 12.0f || dy > 28.0f)
            {
                DrawerOpen = false;
                IsPickingStart = false;
                stateDirty = true;
            }
        });
        sheetHandleHit.RegisterCallback<PointerCancelEvent>(_ => sheetDragging = false);
        mobileSheetHeader.Add(sheetHandleHit);

        VisualElement sheetTitleRow = new VisualElement();
        sheetTitleRow.AddToClassList("mobile-sheet-title-row");
        mobileSheetTitle = new Label("选择目的地");
        mobileSheetTitle.AddToClassList("mobile-sheet-title");
        Button btnCloseMobileSheet = new Button(() =>
        {
            DrawerOpen = false;
            IsPickingStart = false;
            stateDirty = true;
        });
        btnCloseMobileSheet.text = "×";
        btnCloseMobileSheet.focusable = false;
        btnCloseMobileSheet.AddToClassList("close-circle-btn");
        sheetTitleRow.Add(mobileSheetTitle);
        sheetTitleRow.Add(btnCloseMobileSheet);
        mobileSheetHeader.Add(sheetTitleRow);
        roomSheetCard.Add(mobileSheetHeader);

        pickModeBanner = new VisualElement();
        pickModeBanner.AddToClassList("pick-mode-banner");
        pickModeBanner.style.display = DisplayStyle.None;
        pickModeLabel = new Label("选择出发地（点列表或点地图）");
        pickModeLabel.AddToClassList("pick-mode-text");
        Button btnExitPick = new Button(ExitStartPickMode);
        btnExitPick.text = "×";
        btnExitPick.focusable = false;
        btnExitPick.AddToClassList("pick-mode-cancel");
        pickModeBanner.Add(pickModeLabel);
        pickModeBanner.Add(btnExitPick);
        roomSheetCard.Add(pickModeBanner);

        // 分类筛选胶囊（单行平铺不折行；超窄屏支持隐藏滚动条横向滑动）
        ScrollView catScroll = new ScrollView(ScrollViewMode.Horizontal);
        catScroll.name = "chip-scroll";
        catScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        catScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        VisualElement catRow = new VisualElement();
        catRow.AddToClassList("chip-row");
        catScroll.Add(catRow);
        string[] catNames = { "全部", "教室", "卫生间", "电梯", "楼梯", "开水房" };
        for (int i = 0; i < catNames.Length; ++i)
        {
            int idx = i;
            Button chip = new Button(() =>
            {
                CategoryFilterIndex = idx;
                listDirty = true;
                stateDirty = true;
            });
            chip.text = catNames[i];
            chip.focusable = false;
            chip.AddToClassList("chip");
            if (i == catNames.Length - 1) chip.AddToClassList("chip--last");
            categoryChips[i] = chip;
            catRow.Add(chip);
        }
        roomSheetCard.Add(catScroll);

        // 楼栋分段控件
        VisualElement towerSeg = new VisualElement();
        towerSeg.AddToClassList("tower-seg");
        string[] towerNames = { "全部楼栋", "南栋", "北栋" };
        for (int i = 0; i < towerNames.Length; ++i)
        {
            int idx = i;
            Button tb = new Button(() =>
            {
                TowerFilterIndex = idx;
                listDirty = true;
                stateDirty = true;
            });
            tb.text = towerNames[i];
            tb.focusable = false;
            tb.AddToClassList("tower-btn");
            if (i == towerNames.Length - 1) tb.AddToClassList("tower-btn--last");
            towerBtns[i] = tb;
            towerSeg.Add(tb);
        }
        roomSheetCard.Add(towerSeg);

        // 路线偏好（不走楼梯 / 不走电梯，互斥）
        prefRow = new VisualElement();
        prefRow.AddToClassList("pref-row");
        btnAvoidStairs = CreatePrefCheckbox("不走楼梯", false, () => cachedActions.OnToggleAvoidStairs?.Invoke(),
            out boxAvoidStairs, out lblAvoidStairs);
        btnAvoidElevators = CreatePrefCheckbox("不走电梯", true, () => cachedActions.OnToggleAvoidElevators?.Invoke(),
            out boxAvoidElevators, out lblAvoidElevators);
        prefRow.Add(btnAvoidStairs);
        prefRow.Add(btnAvoidElevators);
        roomSheetCard.Add(prefRow);

        listSectionLabel = new Label("当前楼层目的地");
        listSectionLabel.AddToClassList("list-section-label");
        roomSheetCard.Add(listSectionLabel);

        roomListScroll = new ScrollView(ScrollViewMode.Vertical);
        roomListScroll.name = "room-list";
        roomListScroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
        roomListScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        roomSheetCard.Add(roomListScroll);

        // 4. 右上角圆形工具按钮组
        topRightTools = new VisualElement();
        topRightTools.name = "top-right-tools";
        topRightTools.pickingMode = PickingMode.Ignore;
        root.Add(topRightTools);

        // 顶部常驻行：指北针在齿轮左侧
        VisualElement topRightBar = new VisualElement();
        topRightBar.name = "top-right-bar";
        topRightBar.pickingMode = PickingMode.Ignore;
        topRightTools.Add(topRightBar);

        // 指北针（常驻，位于齿轮左侧）
        VisualElement compassWrap = CreateShadowWrap("shadow-circle-wrap", texCircleShadow);
        compassWrap.AddToClassList("top-bar-item-left");
        compassBtn = new Button(() => cachedActions.OnResetNorth?.Invoke());
        compassBtn.focusable = false;
        compassBtn.AddToClassList("circle-tool-btn");
        compassBtn.tooltip = "正北方向（点击归北）";
        compassNeedle = new VisualElement();
        compassNeedle.AddToClassList("tool-icon-24");
        compassNeedle.pickingMode = PickingMode.Ignore;
        compassNeedle.style.backgroundImage = new StyleBackground(texCompass);
        compassBtn.Add(compassNeedle);
        compassWrap.Add(compassBtn);
        topRightBar.Add(compassWrap);

        // 齿轮折叠按钮（收纳其他右上角功能键）
        VisualElement gearWrap = CreateShadowWrap("shadow-circle-wrap", texCircleShadow);
        gearWrap.AddToClassList("top-bar-item");
        toolsMenuBtn = new Button(() =>
        {
            toolsMenuExpanded = !toolsMenuExpanded;
            UpdateToolsMenuVisuals();
        });
        toolsMenuBtn.focusable = false;
        toolsMenuBtn.AddToClassList("circle-tool-btn");
        toolsMenuBtn.tooltip = "展开/收起工具菜单";
        toolsMenuIcon = new VisualElement();
        toolsMenuIcon.AddToClassList("tool-icon-22");
        toolsMenuIcon.pickingMode = PickingMode.Ignore;
        toolsMenuIcon.style.backgroundImage = new StyleBackground(texGear);
        toolsMenuBtn.Add(toolsMenuIcon);
        gearWrap.Add(toolsMenuBtn);
        topRightBar.Add(gearWrap);

        topRightToolsDrawer = new VisualElement();
        topRightToolsDrawer.name = "top-right-tools-drawer";
        topRightToolsDrawer.pickingMode = PickingMode.Ignore;
        topRightToolsDrawer.style.display = DisplayStyle.None;
        topRightTools.Add(topRightToolsDrawer);

        // 中英文切换
        VisualElement langWrap = CreateShadowWrap("shadow-circle-wrap", texCircleShadow);
        btnToggleLang = new Button(() => cachedActions.OnToggleLanguage?.Invoke());
        btnToggleLang.focusable = false;
        btnToggleLang.AddToClassList("circle-tool-btn");
        btnToggleLang.tooltip = "切换中英文 / Switch Language";
        btnToggleLangLabel = new Label("中");
        btnToggleLangLabel.AddToClassList("circle-tool-label");
        btnToggleLangLabel.pickingMode = PickingMode.Ignore;
        btnToggleLang.Add(btnToggleLangLabel);
        langWrap.Add(btnToggleLang);
        topRightToolsDrawer.Add(langWrap);

        // 清除起点和终点（橡皮擦图标）
        VisualElement clearWrap = CreateShadowWrap("shadow-circle-wrap", texCircleShadow);
        clearBtn = new Button(() => cachedActions.OnClearEndpoints?.Invoke());
        clearBtn.focusable = false;
        clearBtn.AddToClassList("circle-tool-btn");
        clearBtn.tooltip = "清除起点和终点";
        VisualElement clearIcon = new VisualElement();
        clearIcon.AddToClassList("tool-icon-22");
        clearIcon.pickingMode = PickingMode.Ignore;
        clearIcon.style.backgroundImage = new StyleBackground(texEraser);
        clearBtn.Add(clearIcon);
        clearWrap.Add(clearBtn);
        topRightToolsDrawer.Add(clearWrap);

        // 操作指南
        VisualElement helpWrap = CreateShadowWrap("shadow-circle-wrap", texCircleShadow);
        helpBtn = new Button(() =>
        {
            bool mobileHint = IsTouchDevice;
            string msg = lastState.IsEnglish
                ? (mobileHint
                    ? "Tap: Start, then Dest · Drag: Pan · Pinch: Zoom"
                    : "L-Click: Destination · L-Drag: Rotate · M-Drag: Pan · R-Click: Start")
                : (mobileHint
                    ? "轻点设起点，再点设终点 · 单指拖动 · 双指缩放"
                    : "左键选目的地 · 左键拖动旋转 · 中键拖动平移 · 右键选出发地");
            ShowToast(msg, 3.8f);
        });
        helpBtn.focusable = false;
        helpBtn.AddToClassList("circle-tool-btn");
        helpBtn.tooltip = "操作指南 / Controls";
        Label helpLabel = new Label("?");
        helpLabel.AddToClassList("circle-tool-label");
        helpLabel.pickingMode = PickingMode.Ignore;
        helpBtn.Add(helpLabel);
        helpWrap.Add(helpBtn);
        topRightToolsDrawer.Add(helpWrap);

        // 5. 右侧竖排楼层切换条（适配无阴影边距的工具钮顶部间距）
        floorRailWrap = CreateShadowWrap("shadow-rail-wrap", texCardShadow);
        floorRailWrap.style.top = 64.0f;
        floorRail = new VisualElement();
        floorRail.name = "floor-rail";
        floorRail.AddToClassList("floating-card");
        floorRailWrap.Add(floorRail);
        root.Add(floorRailWrap);

        // 6. 底部悬浮路线摘要卡片
        bottomRouteWrap = CreateShadowWrap("shadow-bottom-wrap", texCardShadow);
        bottomRouteWrap.style.display = DisplayStyle.None;
        bottomCard = new VisualElement();
        bottomCard.name = "bottom-route-card";
        bottomCard.AddToClassList("floating-card");

        routeSheetHandle = new VisualElement();
        routeSheetHandle.name = "route-sheet-handle";
        routeSheetHandle.AddToClassList("sheet-handle-bar");
        routeSheetHandle.pickingMode = PickingMode.Ignore;
        bottomCard.Add(routeSheetHandle);

        VisualElement rInfo = new VisualElement();
        rInfo.AddToClassList("route-info-col");
        VisualElement rTitleRow = new VisualElement();
        rTitleRow.AddToClassList("route-title-row");
        routeTitleLabel = new Label();
        routeTitleLabel.AddToClassList("route-title");
        mobileRouteCloseBtn = new Button(() => cachedActions.OnCancelRoute?.Invoke());
        mobileRouteCloseBtn.name = "mobile-route-close-btn";
        mobileRouteCloseBtn.text = "×";
        mobileRouteCloseBtn.focusable = false;
        rTitleRow.Add(routeTitleLabel);
        rTitleRow.Add(mobileRouteCloseBtn);
        routeStepsRow = new VisualElement();
        routeStepsRow.AddToClassList("route-steps-row");
        rInfo.Add(rTitleRow);
        rInfo.Add(routeStepsRow);
        bottomCard.Add(rInfo);

        routeActionsRow = new VisualElement();
        routeActionsRow.AddToClassList("route-actions-row");
        btnDemoPlay = new Button(() => cachedActions.OnToggleDemoPlay?.Invoke());
        btnDemoPlay.text = "开始演示";
        btnDemoPlay.focusable = false;
        btnDemoPlay.AddToClassList("primary-pill-btn");
        btnSpeed = new Button(() => cachedActions.OnCycleSpeed?.Invoke());
        btnSpeed.text = "1.5×";
        btnSpeed.focusable = false;
        btnSpeed.AddToClassList("secondary-pill-btn");
        Button btnCancel = new Button(() => cachedActions.OnCancelRoute?.Invoke());
        btnCancel.text = "×";
        btnCancel.focusable = false;
        btnCancel.AddToClassList("close-circle-btn");
        routeActionsRow.Add(btnDemoPlay);
        routeActionsRow.Add(btnSpeed);
        routeActionsRow.Add(btnCancel);
        bottomCard.Add(routeActionsRow);

        bottomRouteWrap.Add(bottomCard);
        root.Add(bottomRouteWrap);

        // 7. 移动端竖屏探索态底部常驻快捷抽屉底栏
        mobilePeekDock = new VisualElement();
        mobilePeekDock.name = "mobile-peek-dock";
        mobilePeekDock.style.display = DisplayStyle.None;
        VisualElement peekHandleHit = new VisualElement();
        peekHandleHit.style.paddingTop = 2;
        peekHandleHit.style.paddingBottom = 8;
        VisualElement peekHandle = new VisualElement();
        peekHandle.AddToClassList("sheet-handle-bar");
        peekHandle.pickingMode = PickingMode.Ignore;
        peekHandleHit.Add(peekHandle);
        peekHandleHit.RegisterCallback<PointerDownEvent>(evt =>
        {
            peekDragging = true;
            peekDragStartY = evt.position.y;
            peekHandleHit.CapturePointer(evt.pointerId);
        });
        peekHandleHit.RegisterCallback<PointerUpEvent>(evt =>
        {
            if (peekHandleHit.HasPointerCapture(evt.pointerId))
            {
                peekHandleHit.ReleasePointer(evt.pointerId);
            }
            if (!peekDragging) return;
            peekDragging = false;
            float dy = evt.position.y - peekDragStartY;
            if (Mathf.Abs(dy) < 12.0f || dy < -24.0f)
            {
                DrawerOpen = true;
                stateDirty = true;
            }
        });
        peekHandleHit.RegisterCallback<PointerCancelEvent>(_ => peekDragging = false);
        mobilePeekDock.Add(peekHandleHit);

        VisualElement quickRow = new VisualElement();
        quickRow.AddToClassList("mobile-quick-row");
        string[] qNamesZh = { "教室", "卫生间", "电梯", "楼梯", "开水房" };
        Texture2D[] qIcons = { texRoom, texRestroom, texElevator, texStair, texWater };
        for (int i = 0; i < 5; ++i)
        {
            int cat = i + 1;
            Button qb = new Button(() =>
            {
                CategoryFilterIndex = cat;
                DrawerOpen = true;
                listDirty = true;
                stateDirty = true;
            });
            qb.focusable = false;
            qb.AddToClassList("mobile-quick-btn");

            VisualElement qIcon = new VisualElement();
            qIcon.AddToClassList("mobile-quick-icon");
            qIcon.pickingMode = PickingMode.Ignore;
            qIcon.style.backgroundImage = new StyleBackground(qIcons[i]);
            qb.Add(qIcon);

            Label qLbl = new Label(qNamesZh[i]);
            qLbl.AddToClassList("mobile-quick-label");
            qLbl.pickingMode = PickingMode.Ignore;
            qb.Add(qLbl);

            mobileQuickBtns[i] = qb;
            mobileQuickLabels[i] = qLbl;
            quickRow.Add(qb);
        }
        mobilePeekDock.Add(quickRow);
        root.Add(mobilePeekDock);
        toastLabel?.BringToFront();
    }

    void RebuildRouteStepPills(HudState state)
    {
        if (routeStepsRow == null) return;
        routeStepsRow.Clear();

        if (state.RouteSteps == null || state.RouteSteps.Count == 0)
        {
            if (!string.IsNullOrEmpty(state.RouteSummary))
            {
                Label fallback = new Label(state.RouteSummary);
                fallback.AddToClassList("route-steps");
                routeStepsRow.Add(fallback);
            }
            return;
        }

        for (int i = 0; i < state.RouteSteps.Count; ++i)
        {
            if (i > 0)
            {
                Label sep = new Label(">");
                sep.AddToClassList("route-step-sep");
                routeStepsRow.Add(sep);
            }

            RouteStep step = state.RouteSteps[i];
            Button pill = new Button(() => cachedActions.OnFocusRouteStep?.Invoke(step.Floor, step.FocusPos));
            pill.text = state.IsEnglish ? step.LabelEn : step.LabelZh;
            pill.focusable = false;
            pill.AddToClassList("route-step-pill");
            if (step.IsTransit) pill.AddToClassList("route-step-pill--transit");
            if (step.Floor == state.ViewedFloor) pill.AddToClassList("route-step-pill--active");
            routeStepsRow.Add(pill);
        }
    }

    void BuildFloorRail(List<int> floors)
    {
        floorRail.Clear();
        floorButtons.Clear();
        floorBtnLabels.Clear();
        floorStartDots.Clear();
        floorDestDots.Clear();

        for (int i = floors.Count - 1; i >= 0; --i)
        {
            int f = floors[i];
            Button btn = new Button(() => cachedActions.OnSelectFloor?.Invoke(f));
            btn.focusable = false;
            btn.AddToClassList("floor-btn");

            Label lbl = new Label(f + "F");
            lbl.AddToClassList("floor-btn-text");
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(lbl);

            VisualElement sDot = new VisualElement();
            sDot.AddToClassList("floor-dot-start");
            sDot.pickingMode = PickingMode.Ignore;
            sDot.style.display = DisplayStyle.None;
            btn.Add(sDot);

            VisualElement dDot = new VisualElement();
            dDot.AddToClassList("floor-dot-dest");
            dDot.pickingMode = PickingMode.Ignore;
            dDot.style.display = DisplayStyle.None;
            btn.Add(dDot);

            floorButtons[f] = btn;
            floorBtnLabels[f] = lbl;
            floorStartDots[f] = sDot;
            floorDestDots[f] = dDot;
            floorRail.Add(btn);
        }
    }

    void RebuildDestinationList(HudState state, string query)
    {
        roomListScroll.Clear();
        string qLower = query.ToLowerInvariant();
        bool globalSearch = !string.IsNullOrEmpty(qLower);

        List<DestinationItem> filtered = new List<DestinationItem>();
        for (int i = 0; i < cachedItems.Count; ++i)
        {
            DestinationItem item = cachedItems[i];
            if (!globalSearch && item.Floor != state.ViewedFloor) continue;
            if (TowerFilterIndex == 1 && item.IsNorth) continue;
            if (TowerFilterIndex == 2 && !item.IsNorth) continue;
            if (CategoryFilterIndex != 0 && item.Category != CategoryFilterIndex) continue;
            if (globalSearch && item.SearchBlob.IndexOf(qLower, StringComparison.Ordinal) < 0) continue;
            filtered.Add(item);
        }

        // “全部”标签下按空间位置（楼层 → 南→北 6m 分排 → 西→东）排列，相邻房间与设施保持聚合
        if (CategoryFilterIndex == 0)
        {
            filtered.Sort((a, b) =>
            {
                int c = a.Floor.CompareTo(b.Floor);
                if (c != 0) return c;
                int rowA = Mathf.RoundToInt(a.WorldPos.z / 6.0f);
                int rowB = Mathf.RoundToInt(b.WorldPos.z / 6.0f);
                c = rowA.CompareTo(rowB);
                if (c != 0) return c;
                c = a.WorldPos.x.CompareTo(b.WorldPos.x);
                if (c != 0) return c;
                return a.Index.CompareTo(b.Index);
            });
        }

        int shown = filtered.Count;
        for (int i = 0; i < filtered.Count; ++i)
        {
            DestinationItem item = filtered[i];

            bool isSelected = state.HasRoute && state.ActiveDestIndex == item.Index;

            Button row = new Button(() =>
            {
                searchField?.Blur();
                if (IsPickingStart) cachedActions.OnSelectStart?.Invoke(item.Index);
                else cachedActions.OnSelectDestination?.Invoke(item.Index);
            });
            row.focusable = false;
            row.AddToClassList("room-row");
            if (isSelected) row.AddToClassList("room-row--selected");

            VisualElement catBadge = new VisualElement();
            catBadge.AddToClassList("room-cat-badge");
            catBadge.AddToClassList(
                item.Category == 2 ? "room-cat-badge--restroom" :
                item.Category == 3 ? "room-cat-badge--elevator" :
                item.Category == 4 ? "room-cat-badge--stair" :
                item.Category == 5 ? "room-cat-badge--water" : "room-cat-badge--room");
            catBadge.pickingMode = PickingMode.Ignore;
            VisualElement catIcon = new VisualElement();
            catIcon.AddToClassList("room-cat-icon");
            catIcon.pickingMode = PickingMode.Ignore;
            catIcon.style.backgroundImage = new StyleBackground(
                item.Category == 2 ? texRestroom :
                item.Category == 3 ? texElevator :
                item.Category == 4 ? texStair :
                item.Category == 5 ? texWater : texRoom);
            catBadge.Add(catIcon);
            row.Add(catBadge);

            VisualElement infoCol = new VisualElement();
            infoCol.AddToClassList("room-row-info");
            infoCol.pickingMode = PickingMode.Ignore;

            Label title = new Label(state.IsEnglish ? item.DisplayNameEn : item.DisplayNameZh);
            title.AddToClassList("room-title");
            title.pickingMode = PickingMode.Ignore;

            string subTxt = isSelected
                ? (state.IsEnglish ? "Current Destination" : "当前目的地")
                : (state.IsEnglish ? item.SubtitleEn : item.SubtitleZh);
            Label sub = new Label(subTxt);
            sub.AddToClassList("room-sub");
            if (isSelected) sub.AddToClassList("room-sub--selected");
            sub.pickingMode = PickingMode.Ignore;

            infoCol.Add(title);
            infoCol.Add(sub);
            row.Add(infoCol);

            Label badge = new Label(item.Floor + "F");
            badge.AddToClassList("room-floor-badge");
            if (isSelected) badge.AddToClassList("room-floor-badge--selected");
            badge.pickingMode = PickingMode.Ignore;
            row.Add(badge);

            roomListScroll.Add(row);
        }

        if (state.IsEnglish)
        {
            listSectionLabel.text = globalSearch
                ? ("Matches · " + shown)
                : (state.ViewedFloor + "F · " + shown + (shown == 1 ? " place" : " places"));
        }
        else
        {
            listSectionLabel.text = globalSearch
                ? ("全楼匹配 · 共 " + shown + " 处")
                : (state.ViewedFloor + "F · 共 " + shown + " 处");
        }

        if (shown == 0)
        {
            Label empty = new Label(state.IsEnglish
                ? "No matching destinations found"
                : "当前筛选条件下暂无匹配目的地");
            empty.AddToClassList("empty-state");
            roomListScroll.Add(empty);
        }
    }

    VisualElement CreateShadowWrap(string className, Texture2D shadowTex)
    {
        VisualElement wrap = new VisualElement();
        wrap.AddToClassList(className);
        wrap.pickingMode = PickingMode.Ignore;
        // 彻底移除外层位图灰影，杜绝卡片展开/收起/滚动时的半透明灰块残影
        return wrap;
    }

    Button CreatePrefCheckbox(string text, bool isLast, Action onClick, out VisualElement checkBox, out Label textLabel)
    {
        Button btn = new Button(onClick);
        btn.focusable = false;
        btn.AddToClassList("pref-toggle-btn");
        if (isLast) btn.AddToClassList("pref-toggle-btn--last");

        checkBox = new VisualElement();
        checkBox.AddToClassList("pref-check-box");
        checkBox.pickingMode = PickingMode.Ignore;

        VisualElement tick = new VisualElement();
        tick.AddToClassList("pref-check-mark");
        tick.pickingMode = PickingMode.Ignore;
        tick.style.backgroundImage = new StyleBackground(texCheck);
        checkBox.Add(tick);

        textLabel = new Label(text);
        textLabel.AddToClassList("pref-label");
        textLabel.pickingMode = PickingMode.Ignore;

        btn.Add(checkBox);
        btn.Add(textLabel);
        return btn;
    }

    Button GetOrCreateRoomButton(int idx)
    {
        while (roomPool.Count <= idx)
        {
            Button btn = new Button();
            btn.focusable = false;
            btn.AddToClassList("map-room-btn");
            btn.clicked += () =>
            {
                if (btn.userData is int destIdx)
                {
                    cachedActions.OnSelectDestination?.Invoke(destIdx);
                }
            };
            mapLabelsLayer.Add(btn);
            roomPool.Add(btn);
        }
        return roomPool[idx];
    }

    Button GetOrCreateFacilityButton(int idx)
    {
        while (facilityPool.Count <= idx)
        {
            Button btn = new Button();
            btn.focusable = false;
            btn.AddToClassList("map-facility-pill");

            VisualElement icon = new VisualElement { name = "fac-icon" };
            icon.AddToClassList("map-facility-icon");
            icon.pickingMode = PickingMode.Ignore;
            btn.Add(icon);

            Label txt = new Label { name = "fac-text" };
            txt.AddToClassList("map-facility-text");
            txt.pickingMode = PickingMode.Ignore;
            btn.Add(txt);

            btn.clicked += () =>
            {
                if (btn.userData is int destIdx)
                {
                    cachedActions.OnSelectDestination?.Invoke(destIdx);
                }
            };
            mapLabelsLayer.Add(btn);
            facilityPool.Add(btn);
        }
        return facilityPool[idx];
    }

    Label GetOrCreateTransitPill(int idx)
    {
        while (transitPool.Count <= idx)
        {
            Label lbl = new Label();
            lbl.AddToClassList("map-transit-pill");
            lbl.pickingMode = PickingMode.Ignore;
            mapLabelsLayer.Add(lbl);
            transitPool.Add(lbl);
        }
        return transitPool[idx];
    }

    bool OverlapsPlaced(Rect candidate)
    {
        for (int i = 0; i < placedLabelRects.Count; ++i)
        {
            if (placedLabelRects[i].Overlaps(candidate)) return true;
        }
        return false;
    }

    bool TryProjectToPanel(Camera cam, Vector3 worldPos, float panelW, float panelH, out Vector2 panelPt)
    {
        panelPt = Vector2.zero;
        Vector3 vp = cam.WorldToViewportPoint(worldPos);
        if (vp.z <= 0.0f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f)
        {
            return false;
        }
        panelPt = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, worldPos, cam);
        return panelPt.x >= -20.0f && panelPt.x <= panelW + 20.0f &&
               panelPt.y >= -20.0f && panelPt.y <= panelH + 20.0f;
    }

    static float EstimateLabelWidth(string text, float fontSize)
    {
        if (string.IsNullOrEmpty(text)) return fontSize;
        float w = 0.0f;
        for (int i = 0; i < text.Length; ++i)
        {
            w += text[i] < 128 ? (fontSize * 0.62f) : (fontSize * 1.02f);
        }
        return w + 4.0f;
    }

    bool TryFitRoomLabelToBounds(
        Camera cam, DestinationItem item, string lbl, float panelW, float panelH, Vector2 fallbackPt,
        out Vector2 centerPt, out float fontSize, out float labelW, out float labelH)
    {
        if (item.WorldSizeXZ.x <= 0.1f || item.WorldSizeXZ.y <= 0.1f)
        {
            centerPt = fallbackPt;
            fontSize = 12.0f;
            labelW = Mathf.Max(28.0f, EstimateLabelWidth(lbl, fontSize));
            labelH = 18.0f;
            return true;
        }

        // 内缩到 84% 房间尺寸，保证与 2.5D 墙体边缘留出安全留白
        float hx = Mathf.Max(0.4f, item.WorldSizeXZ.x * 0.42f);
        float hz = Mathf.Max(0.4f, item.WorldSizeXZ.y * 0.42f);
        Vector3 p = item.WorldPos;

        Vector2 c00 = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, new Vector3(p.x - hx, p.y, p.z - hz), cam);
        Vector2 c10 = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, new Vector3(p.x + hx, p.y, p.z - hz), cam);
        Vector2 c11 = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, new Vector3(p.x + hx, p.y, p.z + hz), cam);
        Vector2 c01 = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, new Vector3(p.x - hx, p.y, p.z + hz), cam);

        centerPt = (c00 + c10 + c11 + c01) * 0.25f;

        // 投影平行四边形内部最大轴对齐矩形（精确处理 2.5D 旋转斜投影）
        Vector2 u = (c10 - c00) * 0.5f;
        Vector2 v = (c01 - c00) * 0.5f;
        float det = Mathf.Abs(u.x * v.y - u.y * v.x);
        float availW = 2.0f * det / Mathf.Max(0.5f, Mathf.Abs(u.y) + Mathf.Abs(v.y));
        float availH = 2.0f * det / Mathf.Max(0.5f, Mathf.Abs(u.x) + Mathf.Abs(v.x));

        const float minFont = 9.0f;
        const float maxFont = 13.0f;
        float minW = EstimateLabelWidth(lbl, minFont);
        float minH = minFont + 3.0f;
        if (availW < minW || availH < minH)
        {
            fontSize = minFont;
            labelW = minW;
            labelH = minH;
            return false;
        }

        float baseW = EstimateLabelWidth(lbl, maxFont);
        float baseH = maxFont + 4.0f;
        float scale = Mathf.Min(1.0f, Mathf.Min(availW / Mathf.Max(1.0f, baseW), availH / Mathf.Max(1.0f, baseH)));
        fontSize = Mathf.Clamp(Mathf.Floor(maxFont * scale * 2.0f) * 0.5f, minFont, maxFont);
        labelW = Mathf.Min(availW, Mathf.Max(minW, EstimateLabelWidth(lbl, fontSize) + 2.0f));
        labelH = Mathf.Min(availH, fontSize + 5.0f);
        return true;
    }

    void RebuildRoomAreaOrder()
    {
        roomOrderByArea.Clear();
        for (int i = 0; i < cachedItems.Count; ++i)
        {
            if (cachedItems[i].Category == 1)
            {
                roomOrderByArea.Add(i);
            }
        }
        roomOrderByArea.Sort((a, b) =>
        {
            float areaA = cachedItems[a].WorldSizeXZ.x * cachedItems[a].WorldSizeXZ.y;
            float areaB = cachedItems[b].WorldSizeXZ.x * cachedItems[b].WorldSizeXZ.y;
            int cmp = areaB.CompareTo(areaA);
            return cmp != 0 ? cmp : cachedItems[a].Index.CompareTo(cachedItems[b].Index);
        });
        cachedRoomAreaCount = cachedItems.Count;
    }

    static void SetClass(VisualElement ve, string className, bool active)
    {
        if (ve == null) return;
        if (active) ve.AddToClassList(className);
        else ve.RemoveFromClassList(className);
    }

    void CreateTextures()
    {
        texCardShadow = CreateBoxShadowTexture(64, 16.0f, 0.11f);
        texCircleShadow = CreateCircleShadowTexture(64, 0.12f);
        texSearch = CreateSearchIconTexture();
        texCompass = CreateCompassIconTexture();
        texGear = CreateGearIconTexture(new Color(0.118f, 0.161f, 0.231f, 1.0f));
        texGearActive = CreateGearIconTexture(Color.white);
        texEraser = CreateEraserIconTexture(new Color(0.118f, 0.161f, 0.231f, 1.0f));
        texRoom = CreateRoomIconTexture();
        texRestroom = CreateRestroomIconTexture();
        texElevator = CreateElevatorIconTexture();
        texStair = CreateStairIconTexture();
        texWater = CreateWaterIconTexture();
        texDestPin = CreateDestPinTexture();
        texChevronDown = CreateChevronIconTexture(false);
        texChevronUp = CreateChevronIconTexture(true);
        texSwap = CreateSwapIconTexture();
        texCheck = CreateCheckIconTexture();
    }

    Texture2D CreateChevronIconTexture(bool up)
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.278f, 0.333f, 0.412f, 1.0f);
        Vector2 left = new Vector2(0.22f, up ? 0.38f : 0.62f);
        Vector2 tip = new Vector2(0.50f, up ? 0.66f : 0.34f);
        Vector2 right = new Vector2(0.78f, up ? 0.38f : 0.62f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float d = Mathf.Min(DistToSegment(p, left, tip), DistToSegment(p, tip, right));
                float a = AaStep(d, 0.068f);
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateSwapIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.278f, 0.333f, 0.412f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float dUp = Mathf.Min(
                    DistToSegment(p, new Vector2(0.32f, 0.20f), new Vector2(0.32f, 0.78f)),
                    Mathf.Min(
                        DistToSegment(p, new Vector2(0.18f, 0.61f), new Vector2(0.32f, 0.78f)),
                        DistToSegment(p, new Vector2(0.46f, 0.61f), new Vector2(0.32f, 0.78f))));
                float dDn = Mathf.Min(
                    DistToSegment(p, new Vector2(0.68f, 0.22f), new Vector2(0.68f, 0.80f)),
                    Mathf.Min(
                        DistToSegment(p, new Vector2(0.54f, 0.39f), new Vector2(0.68f, 0.22f)),
                        DistToSegment(p, new Vector2(0.82f, 0.39f), new Vector2(0.68f, 0.22f))));
                float a = AaStep(Mathf.Min(dUp, dDn), 0.052f);
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateCheckIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Vector2 p0 = new Vector2(0.18f, 0.48f);
        Vector2 p1 = new Vector2(0.41f, 0.25f);
        Vector2 p2 = new Vector2(0.82f, 0.74f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float d = Mathf.Min(DistToSegment(p, p0, p1), DistToSegment(p, p1, p2));
                float a = AaStep(d, 0.088f);
                tex.SetPixel(x, y, new Color(1.0f, 1.0f, 1.0f, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateBoxShadowTexture(int size, float padPx, float maxAlpha)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        float minB = padPx;
        float maxB = size - padPx;

        for (int y = 0; y < size; ++y)
        {
            float py = y + 0.5f + 2.0f; // 轻微向下偏移形成自然投影
            for (int x = 0; x < size; ++x)
            {
                float px = x + 0.5f;
                float dx = Mathf.Max(0.0f, Mathf.Max(minB - px, px - maxB));
                float dy = Mathf.Max(0.0f, Mathf.Max(minB - py, py - maxB));
                float d = Mathf.Sqrt(dx * dx + dy * dy) / padPx;
                float a = Mathf.Clamp01(1.0f - d);
                a = a * a * a * maxAlpha;
                tex.SetPixel(x, y, new Color(0.06f, 0.09f, 0.16f, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateCircleShadowTexture(int size, float maxAlpha)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                float dx = ((x + 0.5f) / size) * 2.0f - 1.0f;
                float dy = (((y + 0.5f) / size) * 2.0f - 1.0f) + 0.06f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((1.0f - r) / 0.45f);
                a = a * a * maxAlpha;
                tex.SetPixel(x, y, new Color(0.06f, 0.09f, 0.16f, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateSearchIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.39f, 0.45f, 0.55f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float ring = Mathf.Abs(Vector2.Distance(new Vector2(px, py), new Vector2(0.42f, 0.58f)) - 0.24f);
                float handle = DistToSegment(new Vector2(px, py), new Vector2(0.58f, 0.42f), new Vector2(0.84f, 0.16f));
                float a = Mathf.Max(AaStep(ring, 0.048f), AaStep(handle, 0.052f));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateCompassIconTexture()
    {
        const int s = 64;
        Texture2D tex = NewIconTex(s);
        Color red = new Color(0.937f, 0.267f, 0.267f, 1.0f);
        Color slate = new Color(0.580f, 0.639f, 0.722f, 1.0f);

        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s - 0.5f;
                float py = (y + 0.5f) / s - 0.5f;
                float halfW = (0.36f - Mathf.Abs(py)) * 0.34f;
                if (Mathf.Abs(py) <= 0.36f && Mathf.Abs(px) <= halfW + 0.025f)
                {
                    float a = Mathf.Clamp01((halfW - Mathf.Abs(px)) / 0.025f + 0.5f);
                    Color col = py >= 0.0f ? red : slate;
                    float centerHole = Vector2.Distance(new Vector2(px, py), Vector2.zero);
                    if (centerHole < 0.055f) col = Color.white;
                    tex.SetPixel(x, y, new Color(col.r, col.g, col.b, a));
                }
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateGearIconTexture(Color c)
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        const float toothPeriod = Mathf.PI * 0.25f; // 8 teeth
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s - 0.5f;
                float py = (y + 0.5f) / s - 0.5f;
                float r = Mathf.Sqrt(px * px + py * py);
                float ang = Mathf.Atan2(py, px) + Mathf.PI;
                float phase = Mathf.Repeat(ang + toothPeriod * 0.5f, toothPeriod) - toothPeriod * 0.5f;
                float toothEdge = 1.0f - Mathf.Clamp01((Mathf.Abs(phase) - 0.145f) / 0.055f);
                float outerR = Mathf.Lerp(0.305f, 0.405f, toothEdge);
                float outer = Mathf.Clamp01((outerR - r) / 0.025f + 0.5f);
                float hole = Mathf.Clamp01((r - 0.135f) / 0.025f + 0.5f);
                float a = outer * hole;
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateEraserIconTexture(Color c)
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        const float invSqrt2 = 0.70710678f;
        Vector2 baseA = new Vector2(0.24f, 0.20f);
        Vector2 baseB = new Vector2(0.78f, 0.20f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float dx = p.x - 0.48f;
                float dy = p.y - 0.52f;
                float u = (dx + dy) * invSqrt2;
                float v = (-dx + dy) * invSqrt2;
                float bdx = Mathf.Abs(u) - 0.255f;
                float bdy = Mathf.Abs(v) - 0.115f;
                float dOuter = Mathf.Sqrt(Mathf.Max(bdx, 0.0f) * Mathf.Max(bdx, 0.0f) +
                    Mathf.Max(bdy, 0.0f) * Mathf.Max(bdy, 0.0f)) + Mathf.Min(Mathf.Max(bdx, bdy), 0.0f) - 0.055f;
                float outline = Mathf.Clamp01((0.033f - Mathf.Abs(dOuter)) / 0.024f + 0.5f);
                float fillTop = Mathf.Clamp01((-dOuter) / 0.024f + 0.5f) * Mathf.Clamp01((u - 0.02f) / 0.024f + 0.5f);
                float divider = Mathf.Clamp01((0.028f - Mathf.Abs(u - 0.02f)) / 0.024f + 0.5f) *
                    Mathf.Clamp01((0.01f - dOuter) / 0.024f + 0.5f);
                float baseLine = Mathf.Clamp01((0.032f - DistToSegment(p, baseA, baseB)) / 0.024f + 0.5f);
                float a = Mathf.Clamp01(Mathf.Max(Mathf.Max(outline, fillTop), Mathf.Max(divider, baseLine)));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateRoomIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.145f, 0.388f, 0.922f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float frame = Mathf.Max(
                    Mathf.Max(RectAa(px, py, 0.18f, 0.16f, 0.25f, 0.84f), RectAa(px, py, 0.75f, 0.16f, 0.82f, 0.84f)),
                    Mathf.Max(RectAa(px, py, 0.18f, 0.16f, 0.82f, 0.23f), RectAa(px, py, 0.18f, 0.77f, 0.82f, 0.84f)));
                float bar = RectAa(px, py, 0.34f, 0.52f, 0.66f, 0.60f);
                float knob = AaStep(Vector2.Distance(new Vector2(px, py), new Vector2(0.62f, 0.40f)), 0.06f);
                float a = Mathf.Clamp01(Mathf.Max(frame, Mathf.Max(bar, knob)));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateRestroomIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.055f, 0.455f, 0.800f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float a = 0.0f;
                // 左侧人形 + 右侧人形 + 中间竖隔线
                a = Mathf.Max(a, AaStep(Vector2.Distance(new Vector2(px, py), new Vector2(0.28f, 0.74f)), 0.095f));
                a = Mathf.Max(a, RectAa(px, py, 0.19f, 0.20f, 0.37f, 0.58f));
                a = Mathf.Max(a, RectAa(px, py, 0.485f, 0.18f, 0.515f, 0.82f));
                a = Mathf.Max(a, AaStep(Vector2.Distance(new Vector2(px, py), new Vector2(0.72f, 0.74f)), 0.095f));
                a = Mathf.Max(a, RectAa(px, py, 0.62f, 0.20f, 0.82f, 0.58f));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateElevatorIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.145f, 0.388f, 0.922f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float box = Mathf.Max(
                    Mathf.Max(RectAa(px, py, 0.14f, 0.14f, 0.21f, 0.86f), RectAa(px, py, 0.79f, 0.14f, 0.86f, 0.86f)),
                    Mathf.Max(RectAa(px, py, 0.14f, 0.14f, 0.86f, 0.21f), RectAa(px, py, 0.14f, 0.79f, 0.86f, 0.86f)));
                float triUp = (py >= 0.52f && py <= 0.72f && Mathf.Abs(px - 0.5f) <= (0.72f - py) * 0.7f) ? 1.0f : 0.0f;
                float triDn = (py >= 0.28f && py <= 0.48f && Mathf.Abs(px - 0.5f) <= (py - 0.28f) * 0.7f) ? 1.0f : 0.0f;
                float a = Mathf.Clamp01(Mathf.Max(box, Mathf.Max(triUp, triDn)));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateStairIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.278f, 0.333f, 0.412f, 1.0f);
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float a = 0.0f;
                a = Mathf.Max(a, RectAa(px, py, 0.14f, 0.22f, 0.38f, 0.36f));
                a = Mathf.Max(a, RectAa(px, py, 0.32f, 0.22f, 0.60f, 0.56f));
                a = Mathf.Max(a, RectAa(px, py, 0.54f, 0.22f, 0.86f, 0.78f));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateWaterIconTexture()
    {
        const int s = 48;
        Texture2D tex = NewIconTex(s);
        Color c = new Color(0.918f, 0.345f, 0.047f, 1.0f); // #EA580C 暖橙热水
        for (int y = 0; y < s; ++y)
        {
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                float py = (y + 0.5f) / s;
                float cup = RectAa(px, py, 0.22f, 0.16f, 0.66f, 0.56f);
                float handleRing = AaStep(Mathf.Abs(Vector2.Distance(new Vector2(px, py), new Vector2(0.66f, 0.38f)) - 0.13f), 0.036f);
                float handle = px >= 0.65f ? handleRing : 0.0f;
                float s1 = DistToSegment(new Vector2(px, py), new Vector2(0.34f, 0.64f), new Vector2(0.38f, 0.84f));
                float s2 = DistToSegment(new Vector2(px, py), new Vector2(0.50f, 0.66f), new Vector2(0.54f, 0.86f));
                float steam = Mathf.Max(AaStep(s1, 0.035f), AaStep(s2, 0.035f));
                float a = Mathf.Clamp01(Mathf.Max(cup, Mathf.Max(handle, steam)));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateDestPinTexture()
    {
        const int w = 136;
        const int h = 168;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color topRed = new Color(0.973f, 0.443f, 0.443f, 1.0f);    // #F87171
        Color midRed = new Color(0.937f, 0.267f, 0.267f, 1.0f);    // #EF4444
        Color darkRed = new Color(0.820f, 0.140f, 0.140f, 1.0f);   // #D12424

        for (int y = 0; y < h; ++y)
        {
            float py = (y + 0.5f) / h;
            for (int x = 0; x < w; ++x)
            {
                float px = (x + 0.5f) / w;
                float cx = 0.50f;
                float cy = 0.64f;

                // 底部地面接触椭圆阴影
                float shDx = (px - cx) / 0.24f;
                float shDy = (py - 0.065f) / 0.048f;
                float shDist = Mathf.Sqrt(shDx * shDx + shDy * shDy);
                float shAlpha = Mathf.Clamp01(1.0f - shDist);
                shAlpha = shAlpha * shAlpha * 0.26f;
                Color outCol = new Color(0.06f, 0.09f, 0.16f, shAlpha);

                // 光滑水滴几何距离场（圆头 + 相切下收尖尾）
                float dHead = Vector2.Distance(new Vector2(px, (py - cy) * (h / (float)w) + cy), new Vector2(cx, cy));
                bool inTail = py >= 0.075f && py <= cy && Mathf.Abs(px - cx) <= (py - 0.075f) * 0.54f;
                float dTail = (py >= 0.075f && py <= cy)
                    ? (Mathf.Abs(px - cx) - (py - 0.075f) * 0.54f)
                    : 1.0f;

                float bodyDist = Mathf.Min(dHead - 0.34f, dTail);
                if (bodyDist < 0.025f)
                {
                    float bodyAlpha = Mathf.Clamp01((0.025f - bodyDist) / 0.028f);
                    float gradT = Mathf.Clamp01((py - 0.075f) / 0.85f);
                    Color col = Color.Lerp(darkRed, gradT < 0.55f ? midRed : topRed, gradT);

                    // 轻微左上角高光
                    float glint = Vector2.Distance(new Vector2(px, py), new Vector2(0.41f, 0.72f));
                    col = Color.Lerp(col, Color.white, Mathf.Clamp01((0.12f - glint) / 0.12f) * 0.22f);

                    // 锐利纯白外描边
                    if (bodyDist > -0.045f)
                    {
                        float borderT = Mathf.Clamp01((bodyDist + 0.045f) / 0.018f);
                        col = Color.Lerp(col, Color.white, borderT);
                    }

                    // 中心白色圆孔与精致内环
                    if (dHead < 0.165f && !inTail)
                    {
                        if (dHead < 0.135f)
                        {
                            float holeT = Mathf.Clamp01((0.135f - dHead) / 0.015f);
                            col = Color.Lerp(darkRed, Color.white, holeT);
                        }
                        else
                        {
                            col = darkRed;
                        }
                    }

                    outCol = Color.Lerp(outCol, new Color(col.r, col.g, col.b, 1.0f), bodyAlpha);
                    outCol.a = Mathf.Max(outCol.a, bodyAlpha);
                }

                tex.SetPixel(x, y, outCol);
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    static Texture2D NewIconTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color[] clear = new Color[size * size];
        tex.SetPixels(clear);
        return tex;
    }

    static float AaStep(float dist, float radius)
    {
        return Mathf.Clamp01((radius - dist) / 0.03f + 0.5f);
    }

    static float RectAa(float px, float py, float x0, float y0, float x1, float y1)
    {
        return (px >= x0 && px <= x1 && py >= y0 && py <= y1) ? 1.0f : 0.0f;
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 1e-6f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }
}
