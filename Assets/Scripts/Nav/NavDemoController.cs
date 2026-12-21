using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;

public class NavDemoController : MonoBehaviour
{
    const float DemoBaseSpeed = 7.5f;
    const float FloorHeight = 4.8f;
    const float LowerFloorScale = 1.0225f;
    const float LowerFloorOffsetX = 18.3282f;
    const float LowerFloorOffsetZ = 0.2420f;
    const float NorthTowerMinZ = 82.0f;
    const float ElevatorCostFactor = 6.0f;
    const float StairsCostFactor = 12.0f;

    // 保持与 BuildingFloorBuilder / BuildingFloorMerger 兼容的序列化字段
    public float baseFloorY = 14.4f;
    public int baseFloor = 4;
    public int floorCount = 5;
    public int floorNumber = 4;
    public float orthographicSize = 48.0f;
    public bool alignLowerFloors = false;
    public float cameraHeightAboveFloor = 4.3f;
    [Header("PC 预览安卓模式（仅 Editor 生效，运行时可按 F2 切换）")]
    public bool previewMobileInEditor = false;

    struct RoomEntry
    {
        public string ObjName;
        public string DisplayNameZh;
        public string DisplayNameEn;
        public string SubtitleZh;
        public string SubtitleEn;
        public string MapLabelZh;
        public string MapLabelEn;
        public int Floor;
        public Vector3 Center;
        public Vector2 WorldSizeXZ;
        public bool IsNorth;
        public int Category; // 1=教室, 2=卫生间, 3=电梯, 4=楼梯, 5=开水房
        public string SearchBlob;
    }

    struct TransitInfo
    {
        public string Key;
        public bool IsElevator;
        public int Floor;
        public Vector3 Position;
    }

    readonly List<RoomEntry> rooms = new List<RoomEntry>();
    readonly List<NavHudOverlay.DestinationItem> hudItems = new List<NavHudOverlay.DestinationItem>();
    readonly List<TransitInfo> transits = new List<TransitInfo>();
    readonly List<int> availableFloors = new List<int>();
    readonly Dictionary<int, GameObject> floorRoots = new Dictionary<int, GameObject>();
    readonly Dictionary<int, Bounds> floorBounds = new Dictionary<int, Bounds>();
    OffMeshLink[] verticalLinks = Array.Empty<OffMeshLink>();

    NavGuidanceVisuals visuals;
    NavHudOverlay hud;
    NavHudOverlay.HudActions hudActions;

    Camera mainCam;
    Vector3 camFocus;
    float camOrthoSize = 42.0f;
    float targetOrthoSize = 42.0f;
    bool is25D = true;
    bool isEnglish = false;
    float camPitch = 58.0f;
    float targetPitch = 58.0f;
    const float Default25DYaw = -28.0f;
    float camYaw = Default25DYaw;
    float targetYaw = Default25DYaw;

    // 鼠标拖拽/点击区分
    bool leftDown;
    bool leftDragged;
    Vector3 leftDownPos;
    Vector3 lastLeftDragPos;
    bool middleDown;
    Vector3 lastMidDragPos;
    bool rightDown;
    bool rightDragged;
    Vector3 rightDownPos;

    // 移动端触控手势状态
    bool touchActive;
    bool touchMoved;
    bool touchStartedOverLabel;
    int activeTouchFingerId = -1;
    Vector2 touchStartPos;
    Vector2 lastTouchPos;
    float touchSuppressMouseUntil;
    float suppressLabelClickUntil;

    bool IsMobileMode
    {
        get
        {
#if UNITY_EDITOR
            if (previewMobileInEditor) return true;
#endif
            return UnityEngine.Device.Application.isMobilePlatform || (hud != null && hud.HasSeenTouchInput);
        }
    }

    // 导航状态
    int viewedFloor;
    Vector3 startPos;
    bool hasStart = true;
    int startFloor;
    string startObjName;
    string startLabelZh = string.Empty;
    string startLabelEn = string.Empty;
    bool hasRoute;
    int activeDestIndex = -1;
    RoomEntry activeDest;
    Vector3[] routePoints;
    readonly List<NavHudOverlay.RouteStep> routeSteps = new List<NavHudOverlay.RouteStep>();
    float totalMeters;
    string routeSummary = string.Empty;
    string statusHint = string.Empty;
    string startupError = string.Empty;
    bool avoidStairs = false;
    bool avoidElevators = false;

    // 演示播放状态
    bool demoPlaying;
    int demoIndex;
    Vector3 demoPos;
    float speedMultiplier = 1.5f;

    void Start()
    {
        try
        {
            StartInternal();
        }
        catch (Exception ex)
        {
            startupError = "Start failed: " + ex.GetType().Name + ": " + ex.Message;
            Debug.LogException(ex);
        }
    }

    void StartInternal()
    {
        if (UnityEngine.Device.Application.isMobilePlatform)
        {
            Application.targetFrameRate = 60;
            Input.multiTouchEnabled = true;
        }

        mainCam = Camera.main;
        viewedFloor = floorNumber;
        startFloor = floorNumber;

        for (int i = 0; i < floorCount; ++i)
        {
            int floor = baseFloor + i;
            GameObject fRoot = GameObject.Find("Floor" + floor);
            if (fRoot != null)
            {
                floorRoots[floor] = fRoot;
            }

            if (LoadFloor(floor, fRoot))
            {
                availableFloors.Add(floor);
            }
        }

        ConfigureVerticalLinks();
        LoadTransitLandings();
        SortAndBuildHudItems();
        BuildFloorBounds();

        visuals = new NavGuidanceVisuals();
        visuals.Initialize(baseFloorY, baseFloor, FloorHeight, IsNearElevator);
        visuals.ApplyLightMinimalistTheme();
        SetupCamera();
        SetViewedFloor(viewedFloor);

        if (IsMobileMode)
        {
            hasStart = false;
            startFloor = -1;
            startObjName = null;
            startLabelZh = string.Empty;
            startLabelEn = string.Empty;
        }
        else
        {
            startPos = FindInitialStartPosition(viewedFloor);
            startFloor = FloorIndexOf(startPos.y);
            hasStart = true;
            UpdateStartDescription(null);
            visuals.SetStartPoint(startPos, startFloor);
        }

        hud = new NavHudOverlay();
#if UNITY_EDITOR
        hud.ForceMobilePreview = previewMobileInEditor;
#endif
        hudActions = new NavHudOverlay.HudActions
        {
            OnSelectFloor = SelectFloorManually,
            OnSelectDestination = idx =>
            {
                if (Time.unscaledTime < suppressLabelClickUntil) return;
                if (IsMobileMode && !hasStart)
                {
                    SetStartByIndex(idx);
                    hud?.ClosePickerAfterSelect();
                    return;
                }
                StartNavigationByIndex(idx);
            },
            OnSelectStart = SetStartByIndex,
            OnSwapEndpoints = SwapStartAndDestination,
            OnFocusRouteStep = FocusRouteStep,
            OnResetNorth = () =>
            {
                bool nearNorth = Mathf.Abs(Mathf.DeltaAngle(targetYaw, 0.0f)) < 1.0f;
                targetYaw = (is25D && nearNorth) ? Default25DYaw : 0.0f;
            },
            OnToggleLanguage = () =>
            {
                isEnglish = !isEnglish;
                if (hasRoute && routePoints != null)
                {
                    routeSummary = BuildRouteSummary(routePoints, activeDest);
                }
                SyncHud();
                hud?.ShowToast(isEnglish ? "Switched to English" : "已切换为中文");
            },
            OnToggleDemoPlay = ToggleDemoPlay,
            OnCycleSpeed = () =>
            {
                speedMultiplier = speedMultiplier < 1.9f ? 2.5f : (speedMultiplier < 3.5f ? 4.0f : 1.0f);
                SyncHud();
            },
            OnCancelRoute = CancelRoute,
            OnClearEndpoints = ClearEndpoints,
            OnToggleAvoidStairs = () =>
            {
                if (avoidElevators) return;
                avoidStairs = !avoidStairs;
                if (hasRoute)
                {
                    StartNavigation(activeDest, activeDestIndex, false);
                }
                else
                {
                    SyncHud();
                }
            },
            OnToggleAvoidElevators = () =>
            {
                if (avoidStairs) return;
                avoidElevators = !avoidElevators;
                if (hasRoute)
                {
                    StartNavigation(activeDest, activeDestIndex, false);
                }
                else
                {
                    SyncHud();
                }
            },
        };
        try
        {
            hud.Initialize(transform);
        }
        catch (Exception ex)
        {
            startupError = "HUD init failed: " + ex.GetType().Name + ": " + ex.Message;
            hud = null;
            Debug.LogException(ex);
        }

        CenterOnFloor(viewedFloor);
        camOrthoSize = targetOrthoSize;
        SyncHud();
        if (IsMobileMode)
        {
            hud?.ShowToast(isEnglish
                ? "Tap to set start, tap again for destination · Drag to pan"
                : "轻点设起点，再点设终点 · 单指拖动 · 双指缩放", 3.4f);
        }
        else
        {
            hud?.ShowToast(isEnglish
                ? "L-Click: Destination · L-Drag: Rotate · M-Drag: Pan · R-Click: Start"
                : "左键选目的地 · 左键拖动旋转 · 中键拖动平移 · 右键选出发地");
        }
    }

    void ConfigureVerticalLinks()
    {
        int jumpArea = NavMesh.GetAreaFromName("Jump");
        if (jumpArea <= 0) jumpArea = 2;

        verticalLinks = FindObjectsByType<OffMeshLink>(FindObjectsSortMode.None);
        for (int i = 0; i < verticalLinks.Length; ++i)
        {
            OffMeshLink link = verticalLinks[i];
            if (link == null) continue;
            link.area = jumpArea;
            bool isElevator = link.name.IndexOf("Elevator", StringComparison.OrdinalIgnoreCase) >= 0;
            link.costOverride = isElevator ? ElevatorCostFactor : StairsCostFactor;
        }
    }

    void OnDestroy()
    {
        visuals?.Dispose();
        hud?.Dispose();
    }

    void OnGUI()
    {
        if (string.IsNullOrEmpty(startupError)) return;
        GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 22,
            wordWrap = true,
            alignment = TextAnchor.MiddleLeft,
        };
        boxStyle.normal.textColor = Color.white;
        GUI.color = new Color(0.85f, 0.15f, 0.15f, 0.92f);
        GUI.Box(new Rect(20, 60, Screen.width - 40, 140), startupError, boxStyle);
    }

    void SetupCamera()
    {
        if (mainCam == null) return;
        mainCam.orthographic = true;
        camOrthoSize = Mathf.Clamp(orthographicSize * 0.65f, 18.0f, 65.0f);
        targetOrthoSize = camOrthoSize;
        mainCam.orthographicSize = camOrthoSize;
        mainCam.nearClipPlane = 5.0f;
        mainCam.farClipPlane = 320.0f;
        mainCam.allowMSAA = true;
        mainCam.allowHDR = false;
        mainCam.clearFlags = CameraClearFlags.SolidColor;
        mainCam.backgroundColor = new Color(0.933f, 0.949f, 0.969f); // 冰雾灰白 #EEF2F7
    }

    void SelectFloorManually(int floor)
    {
        demoPlaying = false;
        visuals.SetDemoMarker(Vector3.zero, -1, false);
        SetViewedFloor(floor);
        EnsureFloorInView(floor);
    }

    void SetViewedFloor(int floor)
    {
        viewedFloor = floor;
        foreach (var kv in floorRoots)
        {
            if (kv.Value != null)
            {
                kv.Value.SetActive(kv.Key == floor);
            }
        }

        camFocus.y = FloorYOf(floor);
        visuals.SetViewedFloor(floor);
        SyncHud();
    }

    void EnsureFloorInView(int floor)
    {
        Vector3 sum = Vector3.zero;
        int cnt = 0;
        for (int i = 0; i < rooms.Count; ++i)
        {
            if (rooms[i].Floor == floor)
            {
                sum += rooms[i].Center;
                ++cnt;
            }
        }
        if (cnt == 0) return;

        Vector3 avg = sum / cnt;
        Vector2 deltaXZ = new Vector2(camFocus.x - avg.x, camFocus.z - avg.z);
        if (deltaXZ.magnitude > 22.0f)
        {
            camFocus = new Vector3(avg.x, FloorYOf(floor), avg.z);
            targetOrthoSize = ComputeIdealOrthoSize(floor);
        }
    }

    void CenterOnFloor(int floor)
    {
        Vector3 sum = Vector3.zero;
        int cnt = 0;
        for (int i = 0; i < rooms.Count; ++i)
        {
            if (rooms[i].Floor == floor)
            {
                sum += rooms[i].Center;
                ++cnt;
            }
        }

        if (cnt > 0)
        {
            Vector3 avg = sum / cnt;
            camFocus = new Vector3(avg.x, FloorYOf(floor), avg.z);
        }
        else
        {
            camFocus = new Vector3(startPos.x, FloorYOf(floor), startPos.z);
        }

        targetOrthoSize = ComputeIdealOrthoSize(floor);
    }

    void BuildFloorBounds()
    {
        floorBounds.Clear();
        for (int i = 0; i < rooms.Count; ++i)
        {
            RoomEntry r = rooms[i];
            Vector3 size = new Vector3(
                Mathf.Max(4.0f, r.WorldSizeXZ.x),
                1.0f,
                Mathf.Max(4.0f, r.WorldSizeXZ.y));
            Bounds rb = new Bounds(r.Center, size);
            if (floorBounds.TryGetValue(r.Floor, out Bounds existing))
            {
                existing.Encapsulate(rb);
                floorBounds[r.Floor] = existing;
            }
            else
            {
                floorBounds[r.Floor] = rb;
            }
        }
    }

    void ClampCamFocusToFloor(int floor)
    {
        if (!floorBounds.TryGetValue(floor, out Bounds b)) return;
        // 保持屏幕中心位于本层建筑范围内，防止网页端/移动端将地图拖出屏幕
        const float padX = 6.0f;
        const float padZ = 10.0f;
        camFocus.x = Mathf.Clamp(camFocus.x, b.min.x - padX, b.max.x + padX);
        camFocus.z = Mathf.Clamp(camFocus.z, b.min.z - padZ, b.max.z + padZ);
    }

    float GetMinOrthoSize()
    {
        float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
        if (aspect < 0.85f)
        {
            // 手机竖屏最大放大保持约 20m 横向视野（2~3 间教室+走廊）
            return Mathf.Clamp(10.0f / Mathf.Max(0.42f, aspect), 14.0f, 22.0f);
        }
        return 10.0f;
    }

    float GetMaxOrthoSize(int floor)
    {
        float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
        if (aspect < 0.85f)
        {
            // 按实测建筑 2.5D 投影尺寸：1F-5F(南北栋) 9:20≈160、9:16≈128；6F-8F(仅南栋) 9:20≈98、9:16≈78
            float target = floor >= 6
                ? (44.0f / Mathf.Max(0.42f, aspect))
                : (72.0f / Mathf.Max(0.42f, aspect));
            return Mathf.Clamp(target, floor >= 6 ? 68.0f : 105.0f, floor >= 6 ? 100.0f : 165.0f);
        }
        return floor >= 6 ? 78.0f : 115.0f;
    }

    float ComputeIdealOrthoSize(int floor)
    {
        float baseSize = floor >= 6 ? 34.0f : 50.0f;
        float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
        if (aspect < 0.85f)
        {
            // 手机竖屏按屏幕宽高比放大初始视野，兼顾南北两栋整体辨识度
            float target = floor >= 6 ? (34.0f / Mathf.Max(0.45f, aspect)) : (58.0f / Mathf.Max(0.42f, aspect));
            return Mathf.Clamp(target, baseSize, Mathf.Min(floor >= 6 ? 76.0f : 130.0f, GetMaxOrthoSize(floor)));
        }
        return baseSize;
    }

    Vector3 FindInitialStartPosition(int floor)
    {
        for (int i = 0; i < rooms.Count; ++i)
        {
            if (rooms[i].Floor == floor && rooms[i].Category == 1)
            {
                if (NavMesh.SamplePosition(rooms[i].Center, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
                {
                    return hit.position;
                }
            }
        }

        Vector3 fallback = new Vector3(68.0f, FloorYOf(floor), 55.0f);
        if (NavMesh.SamplePosition(fallback, out NavMeshHit fallbackHit, 30.0f, NavMesh.AllAreas))
        {
            return fallbackHit.position;
        }
        return fallback;
    }

    bool LoadFloor(int floor, GameObject floorRoot)
    {
        if (LoadFloorFromScene(floor, floorRoot))
        {
            return true;
        }
        return LoadFloorFromResource(floor);
    }

    bool LoadFloorFromScene(int floor, GameObject floorRoot)
    {
        if (floorRoot == null) return false;
        Transform rootTf = floorRoot.transform;
        int loaded = 0;
        float y = FloorYOf(floor) + 0.2f;

        for (int i = 0; i < rootTf.childCount; ++i)
        {
            Transform child = rootTf.GetChild(i);
            string rawName = child.name.Trim();
            if (IsStructuralOrSkippedObject(rawName)) continue;

            Renderer rend = child.GetComponent<Renderer>();
            if (rend == null) continue;

            Vector3 center = rend.bounds.center;
            center.y = y;
            Vector2 sizeXZ = new Vector2(rend.bounds.size.x, rend.bounds.size.z);
            AddRoomEntry(rawName, floor, center, sizeXZ);
            ++loaded;
        }

        return loaded > 0;
    }

    bool LoadFloorFromResource(int floor)
    {
        TextAsset asset = Resources.Load<TextAsset>("Floor" + floor + "Rooms");
        if (asset == null) return false;

        float y = FloorYOf(floor) + 0.2f;
        string[] lines = asset.text.Split('\n');
        int loaded = 0;
        for (int i = 0; i < lines.Length; ++i)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            string[] parts = line.Split(',');
            if (parts.Length != 3) continue;

            if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                if (alignLowerFloors && floor <= 3)
                {
                    x = LowerFloorScale * x + LowerFloorOffsetX;
                    z = LowerFloorScale * z + LowerFloorOffsetZ;
                }

                AddRoomEntry(parts[0].Trim(), floor, new Vector3(x, y, z), new Vector2(7.0f, 7.0f));
                ++loaded;
            }
        }
        return loaded > 0;
    }

    static bool IsStructuralOrSkippedObject(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return true;
        if (string.Equals(rawName, "Wall", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(rawName, "Corridor", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(rawName, "Door", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(rawName, "Ground", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (rawName.StartsWith("OuterWall", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Extra", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Elevator", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Stair", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Shaft", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Outdoor", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Landing_", StringComparison.OrdinalIgnoreCase) ||
            rawName.StartsWith("Nav", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return false;
    }

    void AddRoomEntry(string rawName, int floor, Vector3 center, Vector2 worldSizeXZ)
    {
        bool isNorth = center.z >= NorthTowerMinZ;
        BuildLocalizedRoomInfo(rawName, floor, isNorth,
            out int cat,
            out string dispZh, out string dispEn,
            out string subZh, out string subEn,
            out string mapZh, out string mapEn);

        string searchBlob = (rawName + " " + dispZh + " " + dispEn + " " + subZh + " " + subEn + " " + CategoryKeyword(cat)).ToLowerInvariant();

        rooms.Add(new RoomEntry
        {
            ObjName = rawName,
            DisplayNameZh = dispZh,
            DisplayNameEn = dispEn,
            SubtitleZh = subZh,
            SubtitleEn = subEn,
            MapLabelZh = mapZh,
            MapLabelEn = mapEn,
            Floor = floor,
            Center = center,
            WorldSizeXZ = worldSizeXZ,
            IsNorth = isNorth,
            Category = cat,
            SearchBlob = searchBlob,
        });
    }

    void LoadTransitLandings()
    {
        Transform[] all = FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; ++i)
        {
            string objName = all[i].name;
            if (!objName.StartsWith("Landing_", StringComparison.Ordinal)) continue;
            int fPos = objName.LastIndexOf("_F", StringComparison.Ordinal);
            if (fPos <= 8) continue;

            if (!int.TryParse(objName.Substring(fPos + 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int floor)) continue;
            if (floor < baseFloor || floor >= baseFloor + floorCount) continue;

            string key = objName.Substring(8, fPos - 8);
            Vector3 pos = all[i].position;
            bool isElev = key.StartsWith("Elevator", StringComparison.OrdinalIgnoreCase);
            bool isNorth = pos.z >= NorthTowerMinZ;
            string towerZh = isNorth ? "北栋" : "南栋";
            string towerEn = isNorth ? "North Wing" : "South Wing";
            int cat = isElev ? 3 : 4;

            string dispZh, dispEn, subZh, subEn, mapZh, mapEn;
            if (isElev)
            {
                string num = key.Replace("Elevator", string.Empty);
                dispZh = towerZh + "电梯 " + num + "号";
                dispEn = towerEn + " Lift E" + num;
                subZh = floor + "F · " + towerZh + " · 无障碍直梯";
                subEn = floor + "F · " + towerEn + " · Elevator";
                mapZh = "电梯";
                mapEn = "Lift";
            }
            else
            {
                LocalizeDirection(key.Replace("Stairs", string.Empty), towerZh, towerEn, out string dirZh, out string dirEn);
                dispZh = dirZh + "楼梯";
                dispEn = dirEn + " Stairs";
                subZh = floor + "F · " + towerZh + " · 步行楼梯";
                subEn = floor + "F · " + towerEn + " · Stairs";
                mapZh = "楼梯";
                mapEn = "Stairs";
            }

            transits.Add(new TransitInfo { Key = key, IsElevator = isElev, Floor = floor, Position = pos });
            rooms.Add(new RoomEntry
            {
                ObjName = key,
                DisplayNameZh = dispZh,
                DisplayNameEn = dispEn,
                SubtitleZh = subZh,
                SubtitleEn = subEn,
                MapLabelZh = mapZh,
                MapLabelEn = mapEn,
                Floor = floor,
                Center = pos,
                IsNorth = isNorth,
                Category = cat,
                SearchBlob = (key + " " + dispZh + " " + dispEn + " " + subZh + " " + subEn + " " + CategoryKeyword(cat)).ToLowerInvariant(),
            });
        }
    }

    static void BuildLocalizedRoomInfo(string rawName, int floor, bool isNorth,
        out int cat,
        out string dispZh, out string dispEn,
        out string subZh, out string subEn,
        out string mapZh, out string mapEn)
    {
        string towerZh = isNorth ? "北栋" : "南栋";
        string towerEn = isNorth ? "North Wing" : "South Wing";

        if (rawName.IndexOf("Restroom", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            cat = 2;
            string token = Regex.Replace(rawName.Replace("Restroom", string.Empty), @"\d+$", string.Empty);
            LocalizeDirection(token, towerZh, towerEn, out string dirZh, out string dirEn);
            dispZh = dirZh + "卫生间";
            dispEn = dirEn + " Restroom";
            subZh = floor + "F · " + towerZh + " · 公共卫生间";
            subEn = floor + "F · " + towerEn + " · Restroom";
            mapZh = "卫生间";
            mapEn = "WC";
            return;
        }

        if (rawName.IndexOf("BoilingWater", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            cat = 5;
            dispZh = towerZh + "开水房";
            dispEn = towerEn + " Hot Water";
            subZh = floor + "F · " + towerZh + " · 公共设施";
            subEn = floor + "F · " + towerEn + " · Utility";
            mapZh = "开水房";
            mapEn = "Water";
            return;
        }

        if (rawName.IndexOf("NorthWestUpper", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            cat = 1;
            dispZh = "西北大教室";
            dispEn = "NW Large Room";
            subZh = floor + "F · " + towerZh + " · 教室";
            subEn = floor + "F · " + towerEn + " · Classroom";
            mapZh = "西北教室";
            mapEn = "NW Room";
            return;
        }

        cat = 1;
        string stripped = rawName.StartsWith("Room", StringComparison.OrdinalIgnoreCase)
            ? rawName.Substring(4)
            : rawName;
        // 清理类似 Room7177 的多余楼层尾缀（仅在 4 位数字且末位等于楼层时去尾）
        string fStr = floor.ToString(CultureInfo.InvariantCulture);
        if (stripped.Length == 4 && stripped.EndsWith(fStr, StringComparison.Ordinal) && stripped.StartsWith(fStr, StringComparison.Ordinal))
        {
            stripped = stripped.Substring(0, 3);
        }

        dispZh = stripped + " 教室";
        dispEn = "Room " + stripped;
        subZh = floor + "F · " + towerZh + " · 教室";
        subEn = floor + "F · " + towerEn + " · Classroom";
        mapZh = stripped;
        mapEn = stripped;
    }

    static void LocalizeDirection(string token, string fallbackZh, string fallbackEn, out string zh, out string en)
    {
        if (string.IsNullOrEmpty(token))
        {
            zh = fallbackZh;
            en = fallbackEn;
            return;
        }

        string clean = Regex.Replace(token, @"\d+$", string.Empty);
        switch (clean.ToLowerInvariant())
        {
            case "outdoorne": zh = "东北室外"; en = "NE Outdoor"; return;
            case "outdooreastmid": zh = "东中室外"; en = "East Mid Outdoor"; return;
            case "outdoorwest": zh = "西侧大台阶"; en = "West Grand"; return;
            case "outdooreast": zh = "东侧室外"; en = "East Outdoor"; return;
            case "outdoorsouthmid": zh = "南中大台阶"; en = "South Mid Outdoor"; return;
            case "outdoorcourt": zh = "中庭室外"; en = "Courtyard Outdoor"; return;
            case "outdoorse": zh = "东南室外"; en = "SE Outdoor"; return;
            case "outdooreastupn": zh = "东北上层室外"; en = "NE Upper Outdoor"; return;
            case "outdoorsouthup": zh = "南中上层室外"; en = "South Upper Outdoor"; return;
            case "outdooreastupm": zh = "东中上层室外"; en = "East Mid Upper"; return;
            case "outdooreastups": zh = "东南上层室外"; en = "SE Upper Outdoor"; return;
            case "northwesta": zh = "北A西北"; en = "North A NW"; return;
            case "northeasta": zh = "北A东北"; en = "North A NE"; return;
            case "eastcorea": zh = "东核心A"; en = "East Core A"; return;
            case "eastcore": zh = "东核心"; en = "East Core"; return;
            case "northwests": zh = "南栋西北"; en = "South NW"; return;
            case "northeasts": zh = "南栋东北"; en = "South NE"; return;
            case "northwestn": zh = "北栋西北"; en = "North NW"; return;
            case "northeastn": zh = "北栋东北"; en = "North NE"; return;
            case "southnw": zh = "南栋西北"; en = "South NW"; return;
            case "southne": zh = "南栋东北"; en = "South NE"; return;
            case "southsw": zh = "南栋西南"; en = "South SW"; return;
            case "southse": zh = "南栋东南"; en = "South SE"; return;
            case "souths": zh = "南栋南侧"; en = "South"; return;
            case "northsw": zh = "北栋西南"; en = "North SW"; return;
            case "northse": zh = "北栋东南"; en = "North SE"; return;
            case "eastnorth": zh = "东北侧"; en = "NE Side"; return;
            case "eastd": zh = "东侧"; en = "East"; return;
            case "northwest": zh = "西北"; en = "NW"; return;
            case "northeast": zh = "东北"; en = "NE"; return;
            case "southwest": zh = "西南"; en = "SW"; return;
            case "southeast": zh = "东南"; en = "SE"; return;
            case "northmid": zh = "北中"; en = "North Mid"; return;
            case "southmid": zh = "南中"; en = "South Mid"; return;
            case "northcenter": zh = "北中心"; en = "North Center"; return;
            case "southcenter": zh = "南中心"; en = "South Center"; return;
            case "centernorthb": zh = "中北B"; en = "Center N-B"; return;
            case "centernorth": zh = "中北"; en = "Center North"; return;
            case "northnarrow": zh = "北侧"; en = "North"; return;
            case "north": zh = "北侧"; en = "North"; return;
            case "south": zh = "南侧"; en = "South"; return;
            case "west": zh = "西侧"; en = "West"; return;
            case "east": zh = "东侧"; en = "East"; return;
            case "center": zh = "中心"; en = "Center"; return;
            default:
                zh = fallbackZh;
                en = fallbackEn;
                return;
        }
    }

    void SortAndBuildHudItems()
    {
        rooms.Sort((a, b) =>
        {
            int c = a.Floor.CompareTo(b.Floor);
            if (c != 0) return c;
            c = a.Category.CompareTo(b.Category);
            if (c != 0) return c;
            c = a.IsNorth.CompareTo(b.IsNorth);
            if (c != 0) return c;
            bool aNum = int.TryParse(a.MapLabelZh, out int na);
            bool bNum = int.TryParse(b.MapLabelZh, out int nb);
            if (aNum && bNum) return na.CompareTo(nb);
            if (aNum != bNum) return aNum ? -1 : 1;
            return string.Compare(a.DisplayNameZh, b.DisplayNameZh, StringComparison.OrdinalIgnoreCase);
        });

        hudItems.Clear();
        for (int i = 0; i < rooms.Count; ++i)
        {
            hudItems.Add(new NavHudOverlay.DestinationItem
            {
                Index = i,
                Floor = rooms[i].Floor,
                IsNorth = rooms[i].IsNorth,
                Category = rooms[i].Category,
                DisplayNameZh = rooms[i].DisplayNameZh,
                DisplayNameEn = rooms[i].DisplayNameEn,
                SubtitleZh = rooms[i].SubtitleZh,
                SubtitleEn = rooms[i].SubtitleEn,
                MapLabelZh = rooms[i].MapLabelZh,
                MapLabelEn = rooms[i].MapLabelEn,
                WorldPos = rooms[i].Center,
                WorldSizeXZ = rooms[i].WorldSizeXZ,
                SearchBlob = rooms[i].SearchBlob,
            });
        }
    }

    static string CategoryKeyword(int cat)
    {
        if (cat == 1) return "教室 房间 room classroom";
        if (cat == 2) return "卫生间 厕所 wc restroom toilet";
        if (cat == 3) return "电梯 lift elevator";
        if (cat == 4) return "楼梯 stairs";
        if (cat == 5) return "开水房 热水 饮水 water hot water boiling";
        return string.Empty;
    }

    float FloorYOf(int floor) => baseFloorY + (floor - baseFloor) * FloorHeight;
    int FloorIndexOf(float y) => NavCore.FloorOf(y, baseFloorY, FloorHeight) + baseFloor;

    void Update()
    {
        float dt = Time.deltaTime;
        bool typing = hud != null && hud.IsSearchFocused;

        HandleBackKey();

        if (!typing)
        {
            HandleKeyboard(dt);
        }

        if (!HandleTouchInput() && Time.unscaledTime >= touchSuppressMouseUntil)
        {
            HandleMouseInput();
        }

        if (demoPlaying)
        {
            UpdateDemoPlayback(dt);
        }

        UpdateCameraTransform(dt);
        visuals.UpdateVisuals(dt);
    }

    void LateUpdate()
    {
        if (hud != null)
        {
            SyncHud();
            hud.UpdateAnnotations(mainCam, camYaw, Time.deltaTime, visuals);
        }
    }

    void HandleBackKey()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (hud != null && hud.IsSearchFocused)
        {
            hud.BlurSearch();
            return;
        }
        if (hud != null && hud.DrawerOpen)
        {
            hud.DrawerOpen = false;
            hud.ExitStartPickMode();
            SyncHud();
            return;
        }
        if (hasRoute)
        {
            CancelRoute();
        }
    }

    void PanCameraByScreenDelta(Vector2 delta)
    {
        if (delta.sqrMagnitude <= 0.01f) return;
        float worldPerPx = (camOrthoSize * 2.0f) / Mathf.Max(Screen.height, 1);
        Quaternion yawRot = Quaternion.Euler(0.0f, camYaw, 0.0f);
        Vector3 right = yawRot * Vector3.right;
        Vector3 forward = yawRot * Vector3.forward;
        float pitchSin = Mathf.Max(0.45f, Mathf.Sin(camPitch * Mathf.Deg2Rad));
        camFocus -= right * (delta.x * worldPerPx) + forward * (delta.y * worldPerPx / pitchSin);
    }

    bool HandleTouchInput()
    {
        int count = Input.touchCount;
        if (count == 0)
        {
            touchActive = false;
            activeTouchFingerId = -1;
            return false;
        }

        touchSuppressMouseUntil = Time.unscaledTime + 0.18f;
        if (hud != null) hud.HasSeenTouchInput = true;

        // 双指：纯缩放 + 中心跟随平移（禁用双指旋转，避免与缩放冲突）
        if (count >= 2)
        {
            touchActive = false;
            touchMoved = true;
            activeTouchFingerId = -1;

            Touch t0 = Input.GetTouch(0);
            Touch t1 = Input.GetTouch(1);
            bool card0 = hud != null && hud.IsPointerOverCard(t0.position);
            bool card1 = hud != null && hud.IsPointerOverCard(t1.position);
            if (card0 || card1) return true;

            Vector2 prev0 = t0.position - t0.deltaPosition;
            Vector2 prev1 = t1.position - t1.deltaPosition;
            Vector2 prevVec = prev1 - prev0;
            Vector2 curVec = t1.position - t0.position;
            float prevDist = prevVec.magnitude;
            float curDist = curVec.magnitude;

            if (prevDist > 12.0f && curDist > 12.0f)
            {
                float ratio = prevDist / curDist;
                targetOrthoSize = Mathf.Clamp(targetOrthoSize * ratio, GetMinOrthoSize(), GetMaxOrthoSize(viewedFloor));
            }

            Vector2 prevMid = (prev0 + prev1) * 0.5f;
            Vector2 curMid = (t0.position + t1.position) * 0.5f;
            PanCameraByScreenDelta(curMid - prevMid);
            return true;
        }

        // 单指：拖动平移 / 轻点（无起点时设起点，有起点时设终点）
        Touch t = Input.GetTouch(0);
        if (t.phase == TouchPhase.Began)
        {
            bool overCard = hud != null && hud.IsPointerOverCard(t.position);
            bool overUi = hud != null && hud.IsPointerOverUi(t.position);
            if (!overCard)
            {
                touchActive = true;
                activeTouchFingerId = t.fingerId;
                touchMoved = false;
                touchStartedOverLabel = overUi;
                touchStartPos = t.position;
                lastTouchPos = t.position;
            }
            else
            {
                touchActive = false;
                activeTouchFingerId = -1;
            }
        }
        else if (touchActive && t.fingerId == activeTouchFingerId)
        {
            if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
            {
                Vector2 delta = t.position - lastTouchPos;
                lastTouchPos = t.position;
                if ((t.position - touchStartPos).sqrMagnitude > 196.0f)
                {
                    touchMoved = true;
                }

                if (touchMoved)
                {
                    suppressLabelClickUntil = Time.unscaledTime + 0.14f;
                    PanCameraByScreenDelta(delta);
                }
            }
            else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
            {
                if (t.phase == TouchPhase.Ended && !touchMoved && !touchStartedOverLabel)
                {
                    bool overUi = hud != null && hud.IsPointerOverUi(t.position);
                    if (!overUi)
                    {
                        if (hud != null && hud.IsPortraitLayout && hud.DrawerOpen && !hud.IsPickingStart)
                        {
                            hud.DrawerOpen = false;
                            SyncHud();
                        }
                        else
                        {
                            TrySetDestinationFromClick(t.position);
                        }
                    }
                }
                touchActive = false;
                activeTouchFingerId = -1;
            }
        }

        return true;
    }

    void HandleKeyboard(float dt)
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F2))
        {
            previewMobileInEditor = !previewMobileInEditor;
            if (hud != null) hud.ForceMobilePreview = previewMobileInEditor;
            if (previewMobileInEditor && !hasRoute)
            {
                hasStart = false;
                startFloor = -1;
                startObjName = null;
                startLabelZh = string.Empty;
                startLabelEn = string.Empty;
                visuals.ClearStartPoint();
            }
            SyncHud();
            hud?.ShowToast(previewMobileInEditor
                ? "已开启安卓交互预览（轻点起点→再点终点，左键拖动平移）"
                : "已切回 PC 交互模式", 2.4f);
        }
#endif

        if (Input.GetKeyDown(KeyCode.F))
        {
            hud.DrawerOpen = !hud.DrawerOpen;
            SyncHud();
        }

        if (Input.GetKeyDown(KeyCode.Space))
        {
            CenterOnFloor(viewedFloor);
        }

        for (int i = 0; i < availableFloors.Count; ++i)
        {
            int f = availableFloors[i];
            if (f >= 1 && f <= 9 && Input.GetKeyDown(KeyCode.Alpha0 + f))
            {
                SelectFloorManually(f);
            }
        }

        float ix = 0.0f, iz = 0.0f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) ix -= 1.0f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) ix += 1.0f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) iz -= 1.0f;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) iz += 1.0f;
        if (Mathf.Abs(ix) > 0.01f || Mathf.Abs(iz) > 0.01f)
        {
            Quaternion yawRot = Quaternion.Euler(0.0f, camYaw, 0.0f);
            Vector3 move = (yawRot * new Vector3(ix, 0.0f, iz)).normalized;
            camFocus += move * (Mathf.Max(18.0f, camOrthoSize * 1.1f) * dt);
        }
    }

    void HandleMouseInput()
    {
        bool overUi = hud != null && hud.IsPointerOverUi(Input.mousePosition);
        bool overCard = hud != null && hud.IsPointerOverCard(Input.mousePosition);
        bool mobileMousePreview = IsMobileMode;

        // 左键单击：选点；按住左键拖动：PC 旋转视角，移动端预览模式平移地图
        if (Input.GetMouseButtonDown(0) && !overUi)
        {
            leftDown = true;
            leftDragged = false;
            leftDownPos = Input.mousePosition;
            lastLeftDragPos = Input.mousePosition;
        }

        if (leftDown && Input.GetMouseButton(0))
        {
            Vector3 delta = Input.mousePosition - lastLeftDragPos;
            lastLeftDragPos = Input.mousePosition;
            if ((Input.mousePosition - leftDownPos).sqrMagnitude > 36.0f)
            {
                leftDragged = true;
            }

            if (leftDragged)
            {
                if (mobileMousePreview)
                {
                    PanCameraByScreenDelta(delta);
                }
                else if (is25D)
                {
                    targetYaw += delta.x * 0.35f;
                }
            }
        }

        if (leftDown && Input.GetMouseButtonUp(0))
        {
            if (!leftDragged && !overUi)
            {
                if (hud != null && hud.IsPortraitLayout && hud.DrawerOpen && !hud.IsPickingStart)
                {
                    hud.DrawerOpen = false;
                    SyncHud();
                }
                else
                {
                    TrySetDestinationFromClick(Input.mousePosition);
                }
            }
            leftDown = false;
            leftDragged = false;
        }

        // 按住鼠标中键拖动：平移地图
        if (Input.GetMouseButtonDown(2) && !overCard)
        {
            middleDown = true;
            lastMidDragPos = Input.mousePosition;
        }
        if (Input.GetMouseButtonUp(2))
        {
            middleDown = false;
        }
        if (middleDown && Input.GetMouseButton(2))
        {
            Vector3 delta = Input.mousePosition - lastMidDragPos;
            lastMidDragPos = Input.mousePosition;
            if (delta.sqrMagnitude > 0.01f)
            {
                float worldPerPx = (camOrthoSize * 2.0f) / Mathf.Max(Screen.height, 1);
                Quaternion yawRot = Quaternion.Euler(0.0f, camYaw, 0.0f);
                Vector3 right = yawRot * Vector3.right;
                Vector3 forward = yawRot * Vector3.forward;
                float pitchSin = Mathf.Max(0.45f, Mathf.Sin(camPitch * Mathf.Deg2Rad));
                camFocus -= right * (delta.x * worldPerPx) + forward * (delta.y * worldPerPx / pitchSin);
            }
        }

        // 右键单击：选出发地；按住右键拖动不做任何处理
        if (Input.GetMouseButtonDown(1) && !overCard)
        {
            rightDown = true;
            rightDragged = false;
            rightDownPos = Input.mousePosition;
        }
        if (rightDown && Input.GetMouseButton(1))
        {
            if ((Input.mousePosition - rightDownPos).sqrMagnitude > 36.0f)
            {
                rightDragged = true;
            }
        }
        if (rightDown && Input.GetMouseButtonUp(1))
        {
            if (!rightDragged && !overCard)
            {
                TrySetStartFromClick(Input.mousePosition);
            }
            rightDown = false;
            rightDragged = false;
        }

        if (!overCard)
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                float factor = scroll > 0.0f ? 0.84f : 1.19f;
                targetOrthoSize = Mathf.Clamp(targetOrthoSize * factor, GetMinOrthoSize(), GetMaxOrthoSize(viewedFloor));
            }
        }
    }

    void UpdateCameraTransform(float dt)
    {
        if (mainCam == null) return;
        targetOrthoSize = Mathf.Clamp(targetOrthoSize, GetMinOrthoSize(), GetMaxOrthoSize(viewedFloor));
        ClampCamFocusToFloor(viewedFloor);
        camPitch = Mathf.Lerp(camPitch, targetPitch, Mathf.Clamp01(dt * 10.0f));
        camYaw = Mathf.LerpAngle(camYaw, targetYaw, Mathf.Clamp01(dt * 12.0f));
        camOrthoSize = Mathf.Lerp(camOrthoSize, targetOrthoSize, Mathf.Clamp01(dt * 12.0f));
        mainCam.orthographicSize = camOrthoSize;

        Quaternion rot = Quaternion.Euler(camPitch, camYaw, 0.0f);
        mainCam.transform.rotation = rot;
        mainCam.transform.position = camFocus + rot * Vector3.back * 120.0f;
    }

    void TrySetDestinationFromClick(Vector2 screenPoint)
    {
        if (mainCam == null) return;
        // 选出发地模式，或移动端尚未设置起点时，点击任意位置/房间直接设为出发地
        if ((hud != null && hud.IsPickingStart) || (IsMobileMode && !hasStart))
        {
            TrySetStartFromClick(screenPoint);
            hud?.ExitStartPickMode();
            return;
        }
        Ray ray = mainCam.ScreenPointToRay(screenPoint);

        // 优先匹配点击到的当前楼层房间碰撞体
        if (Physics.Raycast(ray, out RaycastHit hitInfo, 400.0f) && hitInfo.collider != null)
        {
            string hitObjName = hitInfo.collider.gameObject.name;
            for (int i = 0; i < rooms.Count; ++i)
            {
                if (rooms[i].Floor == viewedFloor &&
                    string.Equals(rooms[i].ObjName, hitObjName, StringComparison.OrdinalIgnoreCase))
                {
                    StartNavigation(rooms[i], i);
                    return;
                }
            }
        }

        // 否则在当前楼层地面采样可行走位置作为自定义目的地
        float pickY = FloorYOf(viewedFloor);
        Plane plane = new Plane(Vector3.up, new Vector3(0.0f, pickY, 0.0f));
        if (!plane.Raycast(ray, out float dist)) return;

        Vector3 pt = ray.GetPoint(dist);
        int boxRoomIdx = FindRoomIndexAtFloorPoint(pt, viewedFloor);
        if (boxRoomIdx >= 0)
        {
            StartNavigation(rooms[boxRoomIdx], boxRoomIdx);
            return;
        }
        if (!NavMesh.SamplePosition(pt, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
        {
            hud?.ShowToast(isEnglish
                ? "Outside walkable area. Click a room or hallway."
                : "此处不在可行走面上，请点击房间或走廊");
            return;
        }

        int pinFloor = FloorIndexOf(navHit.position.y);
        bool isNorth = navHit.position.z >= NorthTowerMinZ;
        DescribePoint(navHit.position, pinFloor, null, out string pinZh, out string pinEn);
        RoomEntry customDest = new RoomEntry
        {
            ObjName = null,
            DisplayNameZh = pinZh,
            DisplayNameEn = pinEn,
            Floor = pinFloor,
            Center = navHit.position,
            IsNorth = isNorth,
            Category = 1,
        };
        StartNavigation(customDest, -1);
    }

    void TrySetStartFromClick(Vector2 screenPoint)
    {
        if (mainCam == null) return;
        float pickY = FloorYOf(viewedFloor);
        Ray ray = mainCam.ScreenPointToRay(screenPoint);

        // 优先检测是否右键点中了某个房间碰撞体
        int hitRoomIdx = -1;
        if (Physics.Raycast(ray, out RaycastHit hitInfo, 400.0f) && hitInfo.collider != null)
        {
            string n = hitInfo.collider.gameObject.name;
            for (int i = 0; i < rooms.Count; ++i)
            {
                if (rooms[i].Floor == viewedFloor &&
                    string.Equals(rooms[i].ObjName, n, StringComparison.OrdinalIgnoreCase))
                {
                    hitRoomIdx = i;
                    break;
                }
            }
        }

        Plane plane = new Plane(Vector3.up, new Vector3(0.0f, pickY, 0.0f));
        Vector3 pt = Vector3.zero;
        bool hasPlanePt = plane.Raycast(ray, out float dist);
        if (hasPlanePt) pt = ray.GetPoint(dist);

        // 碰撞体未命中时，兜底按房间包围盒（教室/卫生间/开水房）或 2.6m 内电梯/楼梯落点吸附
        if (hitRoomIdx < 0 && hasPlanePt)
        {
            hitRoomIdx = FindRoomIndexAtFloorPoint(pt, viewedFloor);
        }

        if (hitRoomIdx >= 0)
        {
            RoomEntry r = rooms[hitRoomIdx];
            if (!NavMesh.SamplePosition(r.Center, out NavMeshHit roomHit, 3.5f, NavMesh.AllAreas))
            {
                string nm = isEnglish ? r.DisplayNameEn : r.DisplayNameZh;
                hud?.ShowToast(isEnglish ? ("No walkable floor near " + nm) : (nm + " 附近无可行走面"));
                return;
            }
            startPos = roomHit.position;
            startFloor = r.Floor;
            startObjName = r.ObjName;
            startLabelZh = r.DisplayNameZh;
            startLabelEn = r.DisplayNameEn;
        }
        else
        {
            if (!hasPlanePt) return;
            if (!NavMesh.SamplePosition(pt, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                bool mobileUi = IsMobileMode;
                hud?.ShowToast(isEnglish
                    ? (mobileUi ? "Outside walkable area. Tap a hallway or room floor." : "Outside walkable area. Right-click a hallway or room floor.")
                    : (mobileUi ? "此处不在可行走面上，请点击走廊或房间地面" : "此处不在可行走面上，请右键点击走廊或房间地面"));
                return;
            }
            startPos = hit.position;
            startFloor = FloorIndexOf(startPos.y);
            UpdateStartDescription(null);
        }
        hasStart = true;
        visuals.SetStartPoint(startPos, startFloor);
        if (IsMobileMode && !hasRoute)
        {
            hud?.ShowToast(isEnglish
                ? ("Start: " + startFloor + "F " + startLabelEn + " · Tap for destination")
                : ("起点已设为 " + startFloor + "F " + startLabelZh + " · 再点选目的地"));
        }
        else
        {
            hud?.ShowToast(isEnglish
                ? ("Start: " + startFloor + "F " + startLabelEn)
                : ("出发地已设为 " + startFloor + "F " + startLabelZh));
        }

        if (hasRoute)
        {
            StartNavigation(activeDest, activeDestIndex);
        }
        else
        {
            SyncHud();
        }
    }

    int FindRoomIndexAtFloorPoint(Vector3 pt, int floor)
    {
        int bestRoomIdx = -1;
        float bestArea = float.MaxValue;
        for (int i = 0; i < rooms.Count; ++i)
        {
            RoomEntry rm = rooms[i];
            if (rm.Floor != floor || rm.WorldSizeXZ.x <= 0.1f || rm.WorldSizeXZ.y <= 0.1f) continue;
            if (Mathf.Abs(pt.x - rm.Center.x) <= rm.WorldSizeXZ.x * 0.5f &&
                Mathf.Abs(pt.z - rm.Center.z) <= rm.WorldSizeXZ.y * 0.5f)
            {
                float area = rm.WorldSizeXZ.x * rm.WorldSizeXZ.y;
                if (area < bestArea)
                {
                    bestArea = area;
                    bestRoomIdx = i;
                }
            }
        }
        return bestRoomIdx;
    }

    void SetStartByIndex(int idx)
    {
        if (idx < 0 || idx >= rooms.Count) return;
        RoomEntry r = rooms[idx];
        if (!NavMesh.SamplePosition(r.Center, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
        {
            string nm = isEnglish ? r.DisplayNameEn : r.DisplayNameZh;
            hud?.ShowToast(isEnglish ? ("No walkable floor near " + nm) : (nm + " 附近无可行走面"));
            return;
        }

        startPos = hit.position;
        startFloor = r.Floor;
        startObjName = r.ObjName;
        startLabelZh = r.DisplayNameZh;
        startLabelEn = r.DisplayNameEn;
        hasStart = true;
        visuals.SetStartPoint(startPos, startFloor);
        hud?.ExitStartPickMode();
        if (IsMobileMode && !hasRoute)
        {
            hud?.ShowToast(isEnglish
                ? ("Start: " + startFloor + "F " + startLabelEn + " · Tap for destination")
                : ("起点已设为 " + startFloor + "F " + startLabelZh + " · 再点选目的地"));
        }
        else
        {
            hud?.ShowToast(isEnglish
                ? ("Start: " + startFloor + "F " + startLabelEn)
                : ("出发地已设为 " + startFloor + "F " + startLabelZh));
        }

        if (hasRoute)
        {
            StartNavigation(activeDest, activeDestIndex);
        }
        else
        {
            SetViewedFloor(startFloor);
            camFocus = new Vector3(startPos.x, FloorYOf(startFloor), startPos.z);
            SyncHud();
        }
    }

    void SwapStartAndDestination()
    {
        if (!hasRoute || !hasStart) return;

        Vector3 oldStartPos = startPos;
        int oldStartFloor = startFloor;
        string oldStartObj = startObjName;
        string oldStartZh = startLabelZh;
        string oldStartEn = startLabelEn;

        if (!NavMesh.SamplePosition(activeDest.Center, out NavMeshHit newStartHit, 3.5f, NavMesh.AllAreas))
        {
            return;
        }

        startPos = newStartHit.position;
        startFloor = activeDest.Floor;
        startObjName = activeDest.ObjName;
        startLabelZh = activeDest.DisplayNameZh;
        startLabelEn = activeDest.DisplayNameEn;
        visuals.SetStartPoint(startPos, startFloor);

        int newDestIdx = -1;
        if (!string.IsNullOrEmpty(oldStartObj))
        {
            for (int i = 0; i < rooms.Count; ++i)
            {
                if (rooms[i].Floor == oldStartFloor &&
                    string.Equals(rooms[i].ObjName, oldStartObj, StringComparison.OrdinalIgnoreCase))
                {
                    newDestIdx = i;
                    break;
                }
            }
        }

        RoomEntry newDest = newDestIdx >= 0 ? rooms[newDestIdx] : new RoomEntry
        {
            ObjName = oldStartObj,
            DisplayNameZh = string.IsNullOrEmpty(oldStartZh) ? "走廊选点" : oldStartZh,
            DisplayNameEn = string.IsNullOrEmpty(oldStartEn) ? "Hallway Pin" : oldStartEn,
            Floor = oldStartFloor,
            Center = oldStartPos,
            IsNorth = oldStartPos.z >= NorthTowerMinZ,
            Category = 1,
        };

        StartNavigation(newDest, newDestIdx);
    }

    void FocusRouteStep(int floor, Vector3 focusPos)
    {
        demoPlaying = false;
        visuals.SetDemoMarker(Vector3.zero, -1, false);
        SetViewedFloor(floor);
        camFocus = new Vector3(focusPos.x, FloorYOf(floor), focusPos.z);
        SyncHud();
    }

    void UpdateStartDescription(string hitObjName)
    {
        startObjName = hitObjName;
        DescribePoint(startPos, startFloor, hitObjName, out startLabelZh, out startLabelEn);
    }

    void DescribePoint(Vector3 pos, int floor, string hitObjName, out string zh, out string en)
    {
        // 1. 精确命中房间/设施
        if (!string.IsNullOrEmpty(hitObjName))
        {
            for (int i = 0; i < rooms.Count; ++i)
            {
                if (rooms[i].Floor == floor &&
                    string.Equals(rooms[i].ObjName, hitObjName, StringComparison.OrdinalIgnoreCase))
                {
                    zh = rooms[i].DisplayNameZh;
                    en = rooms[i].DisplayNameEn;
                    return;
                }
            }
        }

        // 2. 走廊 / 大厅 / 电梯厅：反查本层 8 m 内最近地标
        float bestDist = float.MaxValue;
        int bestIdx = -1;
        for (int i = 0; i < rooms.Count; ++i)
        {
            if (rooms[i].Floor != floor) continue;
            Vector2 a = new Vector2(pos.x, pos.z);
            Vector2 b = new Vector2(rooms[i].Center.x, rooms[i].Center.z);
            float d = Vector2.Distance(a, b);
            if (d < bestDist)
            {
                bestDist = d;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0 && bestDist <= 8.0f)
        {
            RoomEntry near = rooms[bestIdx];
            zh = near.DisplayNameZh + "旁";
            en = "Near " + near.DisplayNameEn;
            return;
        }

        // 3. 空旷连廊 / 室外场地
        bool isNorth = pos.z >= NorthTowerMinZ;
        zh = isNorth ? "北栋连廊选点" : "南栋连廊选点";
        en = isNorth ? "North Concourse Pin" : "South Concourse Pin";
    }

    void StartNavigationByIndex(int idx)
    {
        if (idx < 0 || idx >= rooms.Count) return;
        StartNavigation(rooms[idx], idx);
    }

    void StartNavigation(RoomEntry dest, int destIdx, bool closePicker = true)
    {
        if (!hasStart)
        {
            bool mobileUi = IsMobileMode;
            hud?.ShowToast(isEnglish
                ? (mobileUi ? "Tap any room or hallway to set start" : "Set a start point first (R-click map or tap Start slot)")
                : (mobileUi ? "请先点击地图或搜索设置出发地" : "请先设置出发地（右键点击地图，或点击上方出发地槽位）"));
            return;
        }
        Vector3 from = startPos;
        from.y = FloorYOf(startFloor) + 0.15f;
        string destName = isEnglish ? dest.DisplayNameEn : dest.DisplayNameZh;

        if (!NavMesh.SamplePosition(dest.Center, out NavMeshHit targetHit, 3.5f, NavMesh.AllAreas))
        {
            hud?.ShowToast(isEnglish
                ? ("No walkable surface near " + destName)
                : (destName + " 附近没有可行走面"));
            return;
        }

        if (!CalculateSmartPath(from, targetHit.position, startFloor, dest.Floor, out Vector3[] rawCorners))
        {
            bool hasPref = avoidStairs || avoidElevators;
            hud?.ShowToast(isEnglish
                ? (hasPref ? ("No route to " + destName + " with current preferences") : ("No complete path to " + destName))
                : (hasPref ? ("当前偏好下无法规划到达 " + destName + " 的路径") : ("无法规划到达 " + destName + " 的完整路径")));
            SyncHud();
            return;
        }

        int count = NavCore.SimplifyPath(rawCorners, out Vector3[] simplified, out float length);
        if (count < 2)
        {
            hud?.ShowToast(isEnglish ? "Insufficient route waypoints" : "路径点不足，无法生成路线");
            return;
        }

        activeDest = dest;
        activeDestIndex = destIdx;
        routePoints = simplified;
        totalMeters = length;
        hasRoute = true;
        demoPlaying = false;
        routeSummary = BuildRouteSummary(simplified, dest);
        BuildRouteSteps(simplified, dest);

        visuals.SetDestination(targetHit.position, dest.Floor, dest.ObjName, true);
        visuals.SetRoute(simplified);
        visuals.SetDemoMarker(Vector3.zero, -1, false);

        SetViewedFloor(startFloor);
        camFocus = new Vector3(
            Mathf.Lerp(startPos.x, targetHit.position.x, startFloor == dest.Floor ? 0.5f : 0.2f),
            FloorYOf(startFloor),
            Mathf.Lerp(startPos.z, targetHit.position.z, startFloor == dest.Floor ? 0.5f : 0.2f));
        if (closePicker) hud?.ClosePickerAfterSelect();
        SyncHud();
    }

    bool CalculateSmartPath(Vector3 from, Vector3 to, int fromFloor, int toFloor, out Vector3[] rawCorners)
    {
        rawCorners = null;
        bool[] prevActive = new bool[verticalLinks.Length];

        // 起终点同层时优先纯本层步行，避免“坐电梯去别层绕一圈再回来”的反直觉路径；
        // 起终点跨层时优先单部电梯/单组楼梯直达目标层，避免中途下梯去换另一座电梯；
        // 仅在物理确实无法单井道连通（如 5F 北栋 ↔ 7F 南栋需经 4F 连廊）时才回退到全图跨层寻路。
        try
        {
            for (int i = 0; i < verticalLinks.Length; ++i)
            {
                if (verticalLinks[i] == null) continue;
                prevActive[i] = verticalLinks[i].activated;
                verticalLinks[i].activated = false;
            }

            if (fromFloor == toFloor)
            {
                NavMeshPath sameFloorPath = new NavMeshPath();
                if (NavMesh.CalculatePath(from, to, 1 << 0, sameFloorPath) &&
                    sameFloorPath.status == NavMeshPathStatus.PathComplete &&
                    PathStaysOnFloor(sameFloorPath, fromFloor))
                {
                    rawCorners = sameFloorPath.corners;
                    return true;
                }
            }
            else
            {
                // 按井道 Key 汇总各楼层落点
                Dictionary<string, Dictionary<int, TransitInfo>> shafts = new Dictionary<string, Dictionary<int, TransitInfo>>(StringComparer.Ordinal);
                for (int i = 0; i < transits.Count; ++i)
                {
                    TransitInfo t = transits[i];
                    if (!shafts.TryGetValue(t.Key, out Dictionary<int, TransitInfo> perFloor))
                    {
                        perFloor = new Dictionary<int, TransitInfo>();
                        shafts[t.Key] = perFloor;
                    }
                    perFloor[t.Floor] = t;
                }

                int minF = Mathf.Min(fromFloor, toFloor);
                int maxF = Mathf.Max(fromFloor, toFloor);
                int floorDelta = maxF - minF;
                int step = toFloor > fromFloor ? 1 : -1;

                float bestScore = float.MaxValue;
                Vector3[] bestCorners = null;
                NavMeshPath leg1 = new NavMeshPath();
                NavMeshPath leg2 = new NavMeshPath();

                foreach (var kv in shafts)
                {
                    Dictionary<int, TransitInfo> perFloor = kv.Value;
                    bool continuous = true;
                    for (int f = minF; f <= maxF; ++f)
                    {
                        if (!perFloor.ContainsKey(f))
                        {
                            continuous = false;
                            break;
                        }
                    }
                    if (!continuous) continue;

                    TransitInfo startLanding = perFloor[fromFloor];
                    TransitInfo endLanding = perFloor[toFloor];
                    if (avoidStairs && !startLanding.IsElevator) continue;
                    if (avoidElevators && startLanding.IsElevator) continue;

                    if (!NavMesh.SamplePosition(startLanding.Position, out NavMeshHit startHit, 2.5f, 1 << 0) ||
                        !NavMesh.SamplePosition(endLanding.Position, out NavMeshHit endHit, 2.5f, 1 << 0))
                    {
                        continue;
                    }

                    if (!NavMesh.CalculatePath(from, startHit.position, 1 << 0, leg1) ||
                        leg1.status != NavMeshPathStatus.PathComplete ||
                        !PathStaysOnFloor(leg1, fromFloor))
                    {
                        continue;
                    }

                    if (!NavMesh.CalculatePath(endHit.position, to, 1 << 0, leg2) ||
                        leg2.status != NavMeshPathStatus.PathComplete ||
                        !PathStaysOnFloor(leg2, toFloor))
                    {
                        continue;
                    }

                    float verticalCost = startLanding.IsElevator
                        ? (22.0f + floorDelta * 3.5f)
                        : (6.0f + floorDelta * 18.0f);
                    float score = PolylineLength(leg1.corners) + verticalCost + PolylineLength(leg2.corners);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        List<Vector3> stitched = new List<Vector3>(leg1.corners.Length + floorDelta + leg2.corners.Length);
                        stitched.AddRange(leg1.corners);
                        for (int f = fromFloor + step; f != toFloor; f += step)
                        {
                            stitched.Add(perFloor[f].Position);
                        }
                        stitched.AddRange(leg2.corners);
                        bestCorners = stitched.ToArray();
                    }
                }

                if (bestCorners != null && bestCorners.Length >= 2)
                {
                    rawCorners = bestCorners;
                    return true;
                }
            }

            // 回退到全图跨层寻路时依然严格遵守“不走楼梯 / 不走电梯”偏好
            for (int i = 0; i < verticalLinks.Length; ++i)
            {
                OffMeshLink link = verticalLinks[i];
                if (link == null) continue;
                bool isElev = link.name.IndexOf("Elevator", StringComparison.OrdinalIgnoreCase) >= 0;
                bool blocked = (avoidStairs && !isElev) || (avoidElevators && isElev);
                link.activated = !blocked && prevActive[i];
            }

            NavMeshPath fallbackPath = new NavMeshPath();
            if (NavMesh.CalculatePath(from, to, NavMesh.AllAreas, fallbackPath) &&
                fallbackPath.status == NavMeshPathStatus.PathComplete)
            {
                rawCorners = fallbackPath.corners;
                return true;
            }
        }
        finally
        {
            for (int i = 0; i < verticalLinks.Length; ++i)
            {
                if (verticalLinks[i] != null)
                {
                    verticalLinks[i].activated = prevActive[i];
                }
            }
        }

        return false;
    }

    static float PolylineLength(Vector3[] pts)
    {
        if (pts == null || pts.Length < 2) return 0.0f;
        float len = 0.0f;
        for (int i = 1; i < pts.Length; ++i)
        {
            len += Vector3.Distance(pts[i - 1], pts[i]);
        }
        return len;
    }

    bool PathStaysOnFloor(NavMeshPath path, int expectedFloor)
    {
        if (path == null || path.corners == null || path.corners.Length < 2) return false;
        for (int i = 0; i < path.corners.Length; ++i)
        {
            if (FloorIndexOf(path.corners[i].y) != expectedFloor) return false;
        }
        return true;
    }

    void ToggleDemoPlay()
    {
        if (!hasRoute || routePoints == null || routePoints.Length < 2) return;
        demoPlaying = !demoPlaying;
        if (demoPlaying)
        {
            hud?.BlurSearch();
            hud?.ClosePickerAfterSelect();
            demoIndex = 0;
            demoPos = routePoints[0];
            int f = FloorIndexOf(demoPos.y);
            SetViewedFloor(f);
            visuals.SetDemoMarker(demoPos, f, true);
        }
        SyncHud();
    }

    void UpdateDemoPlayback(float dt)
    {
        if (routePoints == null || demoIndex >= routePoints.Length - 1)
        {
            demoPlaying = false;
            SyncHud();
            return;
        }

        Vector3 next = routePoints[demoIndex + 1];
        float step = DemoBaseSpeed * speedMultiplier * dt;
        demoPos = Vector3.MoveTowards(demoPos, next, step);
        int curF = FloorIndexOf(demoPos.y);
        if (curF != viewedFloor)
        {
            SetViewedFloor(curF);
        }
        visuals.SetDemoMarker(demoPos, curF, true);
        camFocus = Vector3.Lerp(camFocus, new Vector3(demoPos.x, FloorYOf(viewedFloor), demoPos.z), Mathf.Clamp01(dt * 4.0f));

        if ((demoPos - next).sqrMagnitude < 0.01f)
        {
            ++demoIndex;
            if (demoIndex >= routePoints.Length - 1)
            {
                demoPlaying = false;
                string destName = isEnglish ? activeDest.DisplayNameEn : activeDest.DisplayNameZh;
                hud?.ShowToast(isEnglish
                    ? ("Arrived at " + activeDest.Floor + "F " + destName)
                    : ("已抵达 " + activeDest.Floor + "F " + destName));
                SyncHud();
            }
        }
    }

    void CancelRoute()
    {
        hasRoute = false;
        activeDestIndex = -1;
        demoPlaying = false;
        routePoints = null;
        routeSteps.Clear();
        visuals.SetRoute(null);
        visuals.SetDestination(Vector3.zero, -1, null, false);
        visuals.SetDemoMarker(Vector3.zero, -1, false);
        if (hud != null && !hud.IsPortraitLayout)
        {
            hud.ExitStartPickMode();
            hud.DrawerOpen = true;
        }
        hud?.ShowToast(isEnglish ? "Route cleared" : "已清除导航路线");
        SyncHud();
    }

    void ClearEndpoints()
    {
        hasStart = false;
        startFloor = -1;
        startObjName = null;
        startLabelZh = string.Empty;
        startLabelEn = string.Empty;
        hasRoute = false;
        activeDestIndex = -1;
        demoPlaying = false;
        routePoints = null;
        routeSteps.Clear();
        totalMeters = 0.0f;
        routeSummary = string.Empty;
        visuals.ClearStartPoint();
        visuals.SetRoute(null);
        visuals.SetDestination(Vector3.zero, -1, null, false);
        visuals.SetDemoMarker(Vector3.zero, -1, false);
        hud?.ExitStartPickMode();
        hud?.ShowToast(isEnglish
            ? (IsMobileMode ? "Cleared · Tap map to set start" : "Start & destination cleared")
            : (IsMobileMode ? "已清除 · 点击地图重设起点" : "已清除起点和终点"));
        SyncHud();
    }

    void BuildRouteSteps(Vector3[] pts, RoomEntry dest)
    {
        routeSteps.Clear();
        if (pts == null || pts.Length < 2) return;

        int startF = FloorIndexOf(pts[0].y);
        routeSteps.Add(new NavHudOverlay.RouteStep
        {
            Floor = startF,
            FocusPos = pts[0],
            LabelZh = startF + "F 出发",
            LabelEn = startF + "F Start",
            IsTransit = false,
        });

        int i = 0;
        while (i < pts.Length - 1)
        {
            float dy = pts[i + 1].y - pts[i].y;
            if (Mathf.Abs(dy) > 1.5f)
            {
                bool isElev = IsNearElevator(pts[i]);
                int fromF = FloorIndexOf(pts[i].y);
                int endIdx = i + 1;
                while (endIdx + 1 < pts.Length && Mathf.Abs(pts[endIdx + 1].y - pts[endIdx].y) > 1.5f)
                {
                    ++endIdx;
                }
                int toF = FloorIndexOf(pts[endIdx].y);
                routeSteps.Add(new NavHudOverlay.RouteStep
                {
                    Floor = toF,
                    FocusPos = pts[endIdx],
                    LabelZh = (isElev ? "电梯 " : "楼梯 ") + fromF + "F→" + toF + "F",
                    LabelEn = (isElev ? "Lift " : "Stairs ") + fromF + "F→" + toF + "F",
                    IsTransit = true,
                });
                i = endIdx;
            }
            else
            {
                ++i;
            }
        }

        routeSteps.Add(new NavHudOverlay.RouteStep
        {
            Floor = dest.Floor,
            FocusPos = pts[pts.Length - 1],
            LabelZh = dest.Floor + "F " + dest.DisplayNameZh,
            LabelEn = dest.Floor + "F " + dest.DisplayNameEn,
            IsTransit = false,
        });
    }

    string BuildRouteSummary(Vector3[] pts, RoomEntry dest)
    {
        StringBuilder sb = new StringBuilder();
        int curF = FloorIndexOf(pts[0].y);
        sb.Append(curF).Append("F");

        int i = 0;
        while (i < pts.Length - 1)
        {
            float dy = pts[i + 1].y - pts[i].y;
            if (Mathf.Abs(dy) > 1.5f)
            {
                bool isElev = IsNearElevator(pts[i]);
                int endIdx = i + 1;
                while (endIdx + 1 < pts.Length && Mathf.Abs(pts[endIdx + 1].y - pts[endIdx].y) > 1.5f)
                {
                    ++endIdx;
                }
                int toF = FloorIndexOf(pts[endIdx].y);
                if (isEnglish)
                {
                    sb.Append("  ›  ").Append(isElev ? "Lift to " : "Stairs to ").Append(toF).Append("F");
                }
                else
                {
                    sb.Append("  ›  ").Append(isElev ? "乘电梯至 " : "走楼梯至 ").Append(toF).Append("F");
                }
                i = endIdx;
            }
            else
            {
                ++i;
            }
        }

        sb.Append("  ›  ").Append(isEnglish ? dest.DisplayNameEn : dest.DisplayNameZh);
        return sb.ToString();
    }

    bool IsNearElevator(Vector3 pos)
    {
        float best = float.MaxValue;
        bool bestIsElev = false;
        for (int i = 0; i < transits.Count; ++i)
        {
            float d = Vector3.Distance(pos, transits[i].Position);
            if (d < best)
            {
                best = d;
                bestIsElev = transits[i].IsElevator;
            }
        }
        return best < 8.0f && bestIsElev;
    }

    void SyncHud()
    {
        if (hud == null) return;
        string startName = hasStart ? (startFloor + "F " + (isEnglish ? startLabelEn : startLabelZh)) : string.Empty;
        string destName = hasRoute ? (activeDest.Floor + "F " + (isEnglish ? activeDest.DisplayNameEn : activeDest.DisplayNameZh)) : string.Empty;
        NavHudOverlay.HudState state = new NavHudOverlay.HudState
        {
            IsEnglish = isEnglish,
            ViewedFloor = viewedFloor,
            StartFloor = hasStart ? startFloor : -1,
            DestFloor = hasRoute ? activeDest.Floor : -1,
            ActiveDestIndex = activeDestIndex,
            Is25D = is25D,
            HasRoute = hasRoute,
            DemoPlaying = demoPlaying,
            SpeedMultiplier = speedMultiplier,
            StartLabel = startName,
            DestinationLabel = destName,
            TotalMeters = totalMeters,
            RouteSummary = routeSummary,
            RouteSteps = routeSteps,
            StatusHint = statusHint,
            AvailableFloors = availableFloors,
            AvoidStairs = avoidStairs,
            AvoidElevators = avoidElevators,
        };
        hud.SyncState(state, hudItems, hudActions);
    }
}
