using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class NavGuidanceVisuals
{
    public struct TransitMarker
    {
        public Vector3 WorldPos;
        public int FromFloor;
        public int ToFloor;
        public bool IsElevator;
    }

    readonly List<Material> ownedMaterials = new List<Material>();
    readonly List<Texture2D> ownedTextures = new List<Texture2D>();
    readonly List<TransitMarker> activeFloorTransits = new List<TransitMarker>();

    NavFloorPropsBuilder propsBuilder;
    Transform backdropTransform;
    Transform startPinRoot;
    Transform startPulseRing;
    Material startPulseMat;
    Transform startPulseRing2;
    Material startPulseMat2;
    Transform destBeaconRoot;
    Transform destRing;
    Material destPulseMat;
    Transform destOutlineRoot;
    Transform demoDotRoot;
    Transform transitRingRoot;

    MeshFilter ribbonFilter;
    MeshRenderer ribbonRenderer;
    Material ribbonMaterial;

    Texture2D ringTexture;
    Texture2D dotTexture;
    Texture2D gridTexture;
    Texture2D stairTreadTexture;

    Vector3[] fullRoutePoints;
    Func<Vector3, bool> elevatorLookup;
    int startFloor = -1;
    int destFloor = -1;
    int currentViewFloor = -1;
    float baseFloorY;
    int baseFloor;
    float floorHeight;

    float pulseTime;
    Vector3 startPos;
    Vector3 destPos;
    bool hasStart;
    bool hasDest;
    bool demoActive;
    Vector3 demoPos;
    int demoFloor;

    Renderer highlightedRoomRenderer;
    Material highlightedRoomOrigMat;
    Material highlightRoomMat;

    public IReadOnlyList<TransitMarker> ActiveFloorTransits => activeFloorTransits;
    public Vector3 StartPosition => startPos;
    public int StartFloor => startFloor;
    public bool HasStart => hasStart;
    public Vector3 DestPosition => destPos;
    public int DestFloor => destFloor;
    public bool HasDest => hasDest;

    public void Initialize(float baseY, int minFloor, float fHeight, Func<Vector3, bool> isElevatorLookup)
    {
        baseFloorY = baseY;
        baseFloor = minFloor;
        floorHeight = fHeight;
        elevatorLookup = isElevatorLookup;

        ringTexture = CreateRingTexture();
        dotTexture = CreateDotTexture();
        gridTexture = CreateArchGridTexture();
        stairTreadTexture = CreateStairTreadTexture();

        highlightRoomMat = CreateFloorMaterial(new Color(0.776f, 0.890f, 1.0f), null, 0.25f, 0.0f, 0.0f); // #C6E3FF
        CreateBackdrop();
        CreateStartPin();
        CreateDestBeacon();
        CreateDestOutline();
        CreateDemoDot();
        CreateTransitRing();
        CreateRibbon();
    }

    public void ApplyLightMinimalistTheme()
    {
        GameObject legacyPathLine = GameObject.Find("PathLine");
        if (legacyPathLine != null) legacyPathLine.SetActive(false);

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.64f, 0.66f, 0.70f);
        RenderSettings.reflectionIntensity = 0.0f;

        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = Application.isMobilePlatform ? ShadowResolution.High : ShadowResolution.VeryHigh;
        QualitySettings.shadowDistance = 160.0f;
        QualitySettings.antiAliasing = Application.isMobilePlatform ? 4 : 8;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; ++i)
        {
            if (lights[i].type == LightType.Directional)
            {
                lights[i].intensity = 0.40f;
                lights[i].color = new Color(1.0f, 0.985f, 0.96f);
                lights[i].shadows = LightShadows.Soft;
                lights[i].shadowStrength = 0.42f;
                lights[i].shadowBias = 0.04f;
                lights[i].shadowNormalBias = 0.25f;
                lights[i].transform.rotation = Quaternion.Euler(52.0f, -38.0f, 0.0f);
            }
        }

        // 方案二：苹果地图 / 高德极简浅色建筑配色表
        Material matOuterWall = CreateWallMaterial(
            new Color(0.290f, 0.337f, 0.400f), // #4A5666 墙顶剖面深石板灰蓝
            new Color(0.863f, 0.890f, 0.925f), // #DCE3EC 墙面冷白
            0.18f);
        Material matInnerWall = CreateWallMaterial(
            new Color(0.541f, 0.588f, 0.651f), // #8A96A6 内隔墙顶面
            new Color(0.898f, 0.918f, 0.945f), // #E5EAF1 内墙立面
            0.15f);
        Material matElevator = CreateWallMaterial(
            new Color(0.361f, 0.408f, 0.471f), // #5C6878 电梯井顶面
            new Color(0.796f, 0.835f, 0.882f), // #CBD5E1 电梯井立面
            0.16f);

        Material matCorridor = CreateFloorMaterial(new Color(0.973f, 0.980f, 0.988f), gridTexture, 0.35f, 0.22f, 1.0f); // #F8FAFC 解析抗锯齿网格
        Material matRoom = CreateFloorMaterial(new Color(0.965f, 0.933f, 0.859f), null, 0.25f, 0.0f, 0.0f);             // #F6EEDB
        Material matLab = CreateFloorMaterial(new Color(0.984f, 0.925f, 0.784f), null, 0.25f, 0.0f, 0.0f);              // #FBECC8
        Material matRestroom = CreateFloorMaterial(new Color(0.843f, 0.925f, 0.980f), null, 0.25f, 0.0f, 0.0f);         // #D7ECFA
        Material matStair = CreateFloorMaterial(new Color(0.886f, 0.910f, 0.941f), stairTreadTexture, 1.05f, 0.62f, 2.0f); // #E2E8F0 解析抗锯齿踏步

        Renderer[] renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        for (int i = 0; i < renderers.Length; ++i)
        {
            Renderer r = renderers[i];
            if (r == null || r == ribbonRenderer) continue;
            string n = r.gameObject.name;
            if (n.StartsWith("Nav", StringComparison.Ordinal)) continue;

            if (n.IndexOf("OuterWall", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.sharedMaterial = matOuterWall;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            else if (string.Equals(n, "Wall", StringComparison.OrdinalIgnoreCase) ||
                     n.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Extra", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool isOuterScale = r.transform.lossyScale.y >= 3.0f;
                r.sharedMaterial = isOuterScale ? matOuterWall : matInnerWall;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            else if (n.IndexOf("Elevator", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.sharedMaterial = matElevator;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            else if (n.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.sharedMaterial = matStair;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            else if (n.IndexOf("Restroom", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.sharedMaterial = matRestroom;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            else if (n.IndexOf("Corridor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Outdoor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.sharedMaterial = matCorridor;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            else if (n.IndexOf("Room", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     (n.Length > 0 && char.IsDigit(n[0])))
            {
                bool wasYellowLab = r.sharedMaterial != null &&
                                    r.sharedMaterial.color.r > 0.90f &&
                                    r.sharedMaterial.color.g > 0.78f &&
                                    r.sharedMaterial.color.b < 0.35f;
                r.sharedMaterial = wasYellowLab ? matLab : matRoom;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            else if (r.sharedMaterial != null)
            {
                StripSpecular(r.sharedMaterial);
                r.receiveShadows = true;
            }
        }

        propsBuilder?.Dispose();
        propsBuilder = new NavFloorPropsBuilder();
        propsBuilder.BuildAllFloors(baseFloor, baseFloorY, floorHeight);
    }

    public void SetViewedFloor(int viewFloor)
    {
        currentViewFloor = viewFloor;
        if (backdropTransform != null)
        {
            float fy = baseFloorY + (viewFloor - baseFloor) * floorHeight;
            backdropTransform.position = new Vector3(85.0f, fy - 0.24f, 80.0f);
        }

        propsBuilder?.SetViewedFloor(viewFloor);
        RebuildVisibleRouteForFloor(viewFloor);
        UpdatePinVisibility();
    }

    public void SetStartPoint(Vector3 pos, int floor)
    {
        hasStart = true;
        startPos = pos;
        startFloor = floor;
        if (startPinRoot != null)
        {
            startPinRoot.position = new Vector3(pos.x, pos.y + 0.21f, pos.z);
        }
        UpdatePinVisibility();
    }

    public void ClearStartPoint()
    {
        hasStart = false;
        startFloor = -1;
        UpdatePinVisibility();
    }

    public void SetDestination(Vector3 pos, int floor, string roomObjName, bool active)
    {
        ClearRoomHighlight();
        hasDest = active;
        destPos = pos;
        destFloor = floor;
        if (destBeaconRoot != null)
        {
            destBeaconRoot.position = new Vector3(pos.x, pos.y + 0.21f, pos.z);
        }

        if (active && !string.IsNullOrEmpty(roomObjName))
        {
            HighlightRoomMesh(floor, roomObjName);
        }
        UpdatePinVisibility();
    }

    public void SetRoute(Vector3[] points)
    {
        fullRoutePoints = points;
        RebuildVisibleRouteForFloor(currentViewFloor);
    }

    public void SetDemoMarker(Vector3 pos, int floor, bool active)
    {
        demoActive = active;
        demoPos = pos;
        demoFloor = floor;
        if (demoDotRoot != null)
        {
            demoDotRoot.position = new Vector3(pos.x, pos.y + 0.24f, pos.z);
        }
        UpdatePinVisibility();
    }

    public void UpdateVisuals(float dt)
    {
        pulseTime += dt;
        // SDF 路线着色器直接使用 GPU _Time.y 驱动圆头箭头流动，无需每帧 CPU 修改材质属性

        if (startPulseRing != null && startPinRoot != null && startPinRoot.gameObject.activeSelf)
        {
            float p1 = (pulseTime * 0.62f) % 1.0f;
            float s1 = Mathf.Lerp(0.9f, 4.2f, p1);
            startPulseRing.localScale = new Vector3(s1, s1, 1.0f);
            if (startPulseMat != null)
            {
                float fade1 = Mathf.Sin(p1 * Mathf.PI) * (1.0f - p1 * 0.40f);
                startPulseMat.SetFloat("_Opacity", fade1 * 0.88f);
            }
            if (startPulseRing2 != null)
            {
                float p2 = (pulseTime * 0.62f + 0.5f) % 1.0f;
                float s2 = Mathf.Lerp(0.9f, 4.2f, p2);
                startPulseRing2.localScale = new Vector3(s2, s2, 1.0f);
                if (startPulseMat2 != null)
                {
                    float fade2 = Mathf.Sin(p2 * Mathf.PI) * (1.0f - p2 * 0.40f);
                    startPulseMat2.SetFloat("_Opacity", fade2 * 0.88f);
                }
            }
        }

        if (destRing != null && destBeaconRoot != null && destBeaconRoot.gameObject.activeSelf)
        {
            float p = (pulseTime * 0.80f) % 1.0f;
            float s = Mathf.Lerp(2.0f, 3.8f, p);
            destRing.localScale = new Vector3(s, s, 1.0f);
            if (destPulseMat != null)
            {
                float fade = Mathf.Sin(p * Mathf.PI) * (1.0f - p * 0.35f);
                destPulseMat.SetFloat("_Opacity", fade * 0.72f);
            }
        }

        if (transitRingRoot != null && transitRingRoot.gameObject.activeSelf)
        {
            float s = 1.0f + Mathf.Sin(pulseTime * 4.0f) * 0.18f;
            transitRingRoot.localScale = new Vector3(s * 2.1f, s * 2.1f, 1.0f);
        }
    }

    public void Dispose()
    {
        propsBuilder?.Dispose();
        propsBuilder = null;
        ClearRoomHighlight();

        if (ribbonFilter != null && ribbonFilter.sharedMesh != null)
        {
            UnityEngine.Object.Destroy(ribbonFilter.sharedMesh);
            ribbonFilter.sharedMesh = null;
        }

        for (int i = 0; i < ownedMaterials.Count; ++i)
        {
            if (ownedMaterials[i] != null) UnityEngine.Object.Destroy(ownedMaterials[i]);
        }
        ownedMaterials.Clear();

        for (int i = 0; i < ownedTextures.Count; ++i)
        {
            if (ownedTextures[i] != null) UnityEngine.Object.Destroy(ownedTextures[i]);
        }
        ownedTextures.Clear();
    }

    void UpdatePinVisibility()
    {
        if (startPinRoot != null) startPinRoot.gameObject.SetActive(hasStart && startFloor == currentViewFloor);
        if (destBeaconRoot != null) destBeaconRoot.gameObject.SetActive(hasDest && destFloor == currentViewFloor);
        if (destOutlineRoot != null) destOutlineRoot.gameObject.SetActive(hasDest && destFloor == currentViewFloor && highlightedRoomRenderer != null);
        if (demoDotRoot != null) demoDotRoot.gameObject.SetActive(demoActive && demoFloor == currentViewFloor);
    }

    void HighlightRoomMesh(int floor, string roomName)
    {
        GameObject floorObj = GameObject.Find("Floor" + floor);
        if (floorObj == null) return;

        Transform t = floorObj.transform.Find(roomName);
        if (t == null) t = floorObj.transform.Find("Room" + roomName);
        if (t == null) return;

        Renderer r = t.GetComponent<Renderer>();
        if (r != null)
        {
            highlightedRoomRenderer = r;
            highlightedRoomOrigMat = r.sharedMaterial;
            r.sharedMaterial = highlightRoomMat;
            PositionDestOutline(r.bounds, baseFloorY + (floor - baseFloor) * floorHeight + 0.045f);
        }
    }

    void PositionDestOutline(Bounds b, float y)
    {
        if (destOutlineRoot == null) return;
        float t = 0.22f;
        float w = Mathf.Max(0.4f, b.size.x);
        float d = Mathf.Max(0.4f, b.size.z);
        destOutlineRoot.position = new Vector3(b.center.x, y, b.center.z);

        Transform north = destOutlineRoot.Find("EdgeN");
        Transform south = destOutlineRoot.Find("EdgeS");
        Transform east = destOutlineRoot.Find("EdgeE");
        Transform west = destOutlineRoot.Find("EdgeW");

        if (north != null) { north.localPosition = new Vector3(0.0f, 0.0f, d * 0.5f - t * 0.5f); north.localScale = new Vector3(w, 0.04f, t); }
        if (south != null) { south.localPosition = new Vector3(0.0f, 0.0f, -d * 0.5f + t * 0.5f); south.localScale = new Vector3(w, 0.04f, t); }
        if (east != null) { east.localPosition = new Vector3(w * 0.5f - t * 0.5f, 0.0f, 0.0f); east.localScale = new Vector3(t, 0.04f, d); }
        if (west != null) { west.localPosition = new Vector3(-w * 0.5f + t * 0.5f, 0.0f, 0.0f); west.localScale = new Vector3(t, 0.04f, d); }
    }

    void ClearRoomHighlight()
    {
        if (highlightedRoomRenderer != null && highlightedRoomOrigMat != null)
        {
            highlightedRoomRenderer.sharedMaterial = highlightedRoomOrigMat;
        }
        highlightedRoomRenderer = null;
        highlightedRoomOrigMat = null;
        if (destOutlineRoot != null) destOutlineRoot.gameObject.SetActive(false);
    }

    int FloorOfY(float y)
    {
        return NavCore.FloorOf(y, baseFloorY, floorHeight) + baseFloor;
    }

    void RebuildVisibleRouteForFloor(int viewFloor)
    {
        activeFloorTransits.Clear();
        if (ribbonFilter == null) return;
        if (transitRingRoot != null) transitRingRoot.gameObject.SetActive(false);

        if (fullRoutePoints == null || fullRoutePoints.Length < 2)
        {
            ClearRibbonMesh(ribbonFilter, ribbonRenderer);
            return;
        }

        List<Vector3> mainVerts = new List<Vector3>();
        List<Vector2> mainUv0 = new List<Vector2>();
        List<Vector2> mainUv1 = new List<Vector2>();
        List<Color> mainColors = new List<Color>();
        List<int> mainTris = new List<int>();

        float distAccum = 0.0f;
        // 方案三：单 Pass 解析 SDF 旗舰双层立体蓝带（总半宽 0.62m：宝石蓝主干 0.35m + 深蓝描边 0.09m + 柔影 0.18m）
        const float totalHalfW = 0.62f;
        const float mainLiftY = 0.16f;
        List<Vector3> floorSubpath = new List<Vector3>();

        int i = 0;
        while (i < fullRoutePoints.Length - 1)
        {
            Vector3 a = fullRoutePoints[i];
            Vector3 b = fullRoutePoints[i + 1];
            float segLen = Vector3.Distance(a, b);
            if (segLen < 0.02f)
            {
                ++i;
                continue;
            }

            int fa = FloorOfY(a.y);
            int fb = FloorOfY(b.y);

            if (fa != fb)
            {
                if (floorSubpath.Count >= 2)
                {
                    EmitSmoothedSubpath(floorSubpath, ref distAccum, totalHalfW, mainLiftY,
                        mainVerts, mainUv0, mainUv1, mainColors, mainTris);
                }
                floorSubpath.Clear();

                bool isElev = elevatorLookup != null && elevatorLookup(a);
                int endIdx = i + 1;
                while (endIdx + 1 < fullRoutePoints.Length &&
                       FloorOfY(fullRoutePoints[endIdx + 1].y) != FloorOfY(fullRoutePoints[endIdx].y))
                {
                    ++endIdx;
                }
                int finalFloor = FloorOfY(fullRoutePoints[endIdx].y);

                if (fa == viewFloor)
                {
                    activeFloorTransits.Add(new TransitMarker
                    {
                        WorldPos = a,
                        FromFloor = fa,
                        ToFloor = finalFloor,
                        IsElevator = isElev,
                    });
                    if (transitRingRoot != null)
                    {
                        transitRingRoot.position = new Vector3(a.x, a.y + 0.16f, a.z);
                        transitRingRoot.gameObject.SetActive(true);
                    }
                }
                else if (finalFloor == viewFloor)
                {
                    Vector3 arrivePos = fullRoutePoints[endIdx];
                    activeFloorTransits.Add(new TransitMarker
                    {
                        WorldPos = arrivePos,
                        FromFloor = fa,
                        ToFloor = finalFloor,
                        IsElevator = isElev,
                    });
                    if (transitRingRoot != null)
                    {
                        transitRingRoot.position = new Vector3(arrivePos.x, arrivePos.y + 0.16f, arrivePos.z);
                        transitRingRoot.gameObject.SetActive(true);
                    }
                }

                distAccum += Vector3.Distance(a, fullRoutePoints[endIdx]);
                i = endIdx;
                continue;
            }

            if (fa == viewFloor)
            {
                if (floorSubpath.Count == 0)
                {
                    floorSubpath.Add(a);
                }
                floorSubpath.Add(b);
            }
            else
            {
                if (floorSubpath.Count >= 2)
                {
                    EmitSmoothedSubpath(floorSubpath, ref distAccum, totalHalfW, mainLiftY,
                        mainVerts, mainUv0, mainUv1, mainColors, mainTris);
                }
                floorSubpath.Clear();
                distAccum += segLen;
            }

            ++i;
        }
        if (floorSubpath.Count >= 2)
        {
            EmitSmoothedSubpath(floorSubpath, ref distAccum, totalHalfW, mainLiftY,
                mainVerts, mainUv0, mainUv1, mainColors, mainTris);
        }

        AssignRibbonMesh(ribbonFilter, ribbonRenderer, "NavAzureRouteMesh",
            mainVerts, mainUv0, mainUv1, mainColors, mainTris);
    }

    static void ClearRibbonMesh(MeshFilter mf, MeshRenderer mr)
    {
        if (mf != null)
        {
            if (mf.sharedMesh != null) UnityEngine.Object.Destroy(mf.sharedMesh);
            mf.sharedMesh = null;
        }
        if (mr != null) mr.enabled = false;
    }

    static void AssignRibbonMesh(
        MeshFilter mf, MeshRenderer mr, string meshName,
        List<Vector3> verts, List<Vector2> uv0, List<Vector2> uv1, List<Color> colors, List<int> tris)
    {
        if (mf == null || mr == null) return;
        if (verts.Count == 0)
        {
            ClearRibbonMesh(mf, mr);
            return;
        }

        if (mf.sharedMesh != null) UnityEngine.Object.Destroy(mf.sharedMesh);
        Mesh mesh = new Mesh();
        mesh.name = meshName;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);
        mesh.SetColors(colors);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
        mr.enabled = true;
    }

    static void EmitSmoothedSubpath(
        List<Vector3> rawPts, ref float distAccum, float totalHalfW, float liftY,
        List<Vector3> verts, List<Vector2> uv0, List<Vector2> uv1, List<Color> colors, List<int> tris)
    {
        List<Vector3> cornerPivots = new List<Vector3>();
        List<Vector3> filleted = BuildFilletedSubpath(rawPts, 1.45f, 16, cornerPivots);
        List<Vector3> smooth = SubdivideLongSegments(filleted, 1.2f);
        if (smooth.Count < 2) return;

        List<float> cumDist = new List<float>(smooth.Count) { distAccum };
        for (int k = 1; k < smooth.Count; ++k)
        {
            cumDist.Add(cumDist[k - 1] + Vector3.Distance(smooth[k - 1], smooth[k]));
        }
        distAccum = cumDist[cumDist.Count - 1];

        AppendSdfRibbonStrip(smooth, cumDist, cornerPivots, totalHalfW, liftY, verts, uv0, uv1, colors, tris);
    }

    static List<Vector3> BuildFilletedSubpath(List<Vector3> pts, float maxRadius, int arcSegments, List<Vector3> cornerPivots)
    {
        List<Vector3> res = new List<Vector3>();
        if (pts == null || pts.Count == 0) return res;
        res.Add(pts[0]);
        if (pts.Count == 2) { res.Add(pts[1]); return res; }

        for (int i = 1; i < pts.Count - 1; ++i)
        {
            Vector3 prev = pts[i - 1];
            Vector3 curr = pts[i];
            Vector3 next = pts[i + 1];
            Vector3 inFlat = new Vector3(curr.x - prev.x, 0.0f, curr.z - prev.z);
            Vector3 outFlat = new Vector3(next.x - curr.x, 0.0f, next.z - curr.z);
            float lenIn = inFlat.magnitude;
            float lenOut = outFlat.magnitude;
            if (lenIn < 0.08f || lenOut < 0.08f) { res.Add(curr); continue; }

            Vector3 dIn = inFlat / lenIn;
            Vector3 dOut = outFlat / lenOut;
            float dot = Mathf.Clamp(Vector3.Dot(dIn, dOut), -1.0f, 1.0f);
            if (dot > 0.985f) { res.Add(curr); continue; }

            float radius = Mathf.Min(maxRadius, Mathf.Min(lenIn, lenOut) * 0.42f);
            Vector3 pStart = curr - dIn * radius;
            Vector3 pEnd = curr + dOut * radius;
            pStart.y = curr.y;
            pEnd.y = curr.y;

            // 明显拐弯（转角 > ~32°）记录圆弧中点，用于绘制精致弯道白点
            if (dot < 0.85f && cornerPivots != null)
            {
                Vector3 arcMid = 0.25f * pStart + 0.50f * curr + 0.25f * pEnd;
                if (cornerPivots.Count == 0 || Vector3.Distance(arcMid, cornerPivots[cornerPivots.Count - 1]) > 1.6f)
                {
                    cornerPivots.Add(arcMid);
                }
            }

            for (int s = 0; s <= arcSegments; ++s)
            {
                float t = s / (float)arcSegments;
                float omt = 1.0f - t;
                Vector3 q = omt * omt * pStart + 2.0f * omt * t * curr + t * t * pEnd;
                if (res.Count == 0 || (q - res[res.Count - 1]).sqrMagnitude > 0.0004f)
                {
                    res.Add(q);
                }
            }
        }
        Vector3 last = pts[pts.Count - 1];
        if ((last - res[res.Count - 1]).sqrMagnitude > 0.0004f) res.Add(last);
        return res;
    }

    static List<Vector3> SubdivideLongSegments(List<Vector3> pts, float maxStep)
    {
        if (pts == null || pts.Count < 2) return pts;
        List<Vector3> res = new List<Vector3>(pts.Count * 2);
        res.Add(pts[0]);
        for (int i = 1; i < pts.Count; ++i)
        {
            Vector3 a = pts[i - 1];
            Vector3 b = pts[i];
            float dist = Vector3.Distance(a, b);
            if (dist > maxStep)
            {
                int steps = Mathf.CeilToInt(dist / maxStep);
                for (int s = 1; s < steps; ++s)
                {
                    res.Add(Vector3.Lerp(a, b, s / (float)steps));
                }
            }
            res.Add(b);
        }
        return res;
    }

    static void AppendSdfRibbonStrip(
        List<Vector3> pts, List<float> cumDist, List<Vector3> cornerPivots,
        float totalHalfW, float liftY,
        List<Vector3> verts, List<Vector2> uv0, List<Vector2> uv1, List<Color> colors, List<int> tris)
    {
        if (pts.Count < 2) return;
        int baseVertex = verts.Count;
        float subStartDist = cumDist[0];
        float subEndDist = cumDist[cumDist.Count - 1];

        Vector3 startDir = Vector3.forward;
        Vector3 endDir = Vector3.forward;

        for (int i = 0; i < pts.Count; ++i)
        {
            Vector3 dir;
            if (i == 0) dir = pts[1] - pts[0];
            else if (i == pts.Count - 1) dir = pts[i] - pts[i - 1];
            else
            {
                Vector3 d0 = new Vector3(pts[i].x - pts[i - 1].x, 0.0f, pts[i].z - pts[i - 1].z).normalized;
                Vector3 d1 = new Vector3(pts[i + 1].x - pts[i].x, 0.0f, pts[i + 1].z - pts[i].z).normalized;
                dir = d0 + d1;
                if (dir.sqrMagnitude < 0.001f) dir = d1;
            }
            dir.y = 0.0f;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
            if (i == 0) startDir = dir;
            if (i == pts.Count - 1) endDir = dir;

            Vector3 right = new Vector3(-dir.z, 0.0f, dir.x);
            float miter = totalHalfW;
            if (i > 0 && i < pts.Count - 1)
            {
                Vector3 d0 = new Vector3(pts[i].x - pts[i - 1].x, 0.0f, pts[i].z - pts[i - 1].z).normalized;
                Vector3 n0 = new Vector3(-d0.z, 0.0f, d0.x);
                float cosHalf = Mathf.Max(0.65f, Vector3.Dot(right, n0));
                miter = Mathf.Min(totalHalfW * 1.32f, totalHalfW / cosHalf);
            }

            // 在起终点端头与弯道白点附近平滑淡出箭头，避免视觉打架
            float dFromEnds = Mathf.Min(cumDist[i] - subStartDist, subEndDist - cumDist[i]);
            float chevW = Mathf.Clamp01((dFromEnds - 0.55f) / 0.45f);
            for (int c = 0; c < cornerPivots.Count; ++c)
            {
                float dCorner = Vector2.Distance(new Vector2(pts[i].x, pts[i].z), new Vector2(cornerPivots[c].x, cornerPivots[c].z));
                chevW = Mathf.Min(chevW, Mathf.Clamp01((dCorner - 0.55f) / 0.45f));
            }

            Vector3 center = new Vector3(pts[i].x, pts[i].y + liftY, pts[i].z);
            Color vCol = new Color(chevW, 0.0f, 0.0f, 1.0f);
            verts.Add(center - right * miter);
            verts.Add(center + right * miter);
            uv0.Add(new Vector2(cumDist[i], -1.0f));
            uv0.Add(new Vector2(cumDist[i],  1.0f));
            uv1.Add(Vector2.zero);
            uv1.Add(Vector2.zero);
            colors.Add(vCol);
            colors.Add(vCol);
        }

        // 单面朝上三角形（彻底消除透明双面叠画）
        for (int i = 0; i < pts.Count - 1; ++i)
        {
            int idx = baseVertex + i * 2;
            tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 3);
            tris.Add(idx + 0); tris.Add(idx + 3); tris.Add(idx + 2);
        }

        // 无重叠半圆端帽（与直段严丝合缝，柔影与深蓝描边零重影）
        Vector3 pStart = new Vector3(pts[0].x, pts[0].y + liftY, pts[0].z);
        Vector3 pEnd = new Vector3(pts[pts.Count - 1].x, pts[pts.Count - 1].y + liftY, pts[pts.Count - 1].z);
        AddSemiCapFan(verts, uv0, uv1, colors, tris, pStart, -startDir, totalHalfW);
        AddSemiCapFan(verts, uv0, uv1, colors, tris, pEnd, endDir, totalHalfW);

        // 弯道精致白点（略抬高 0.005m 且绘制于蓝带之后，保证清晰叠加在拐点中心）
        for (int c = 0; c < cornerPivots.Count; ++c)
        {
            Vector3 p = new Vector3(cornerPivots[c].x, cornerPivots[c].y + liftY + 0.005f, cornerPivots[c].z);
            AddCornerPivotDot(verts, uv0, uv1, colors, tris, p, 0.21f);
        }
    }

    static void AddSemiCapFan(
        List<Vector3> verts, List<Vector2> uv0, List<Vector2> uv1, List<Color> colors, List<int> tris,
        Vector3 center, Vector3 outwardDir, float radius)
    {
        const int segs = 14;
        Vector3 fwd = new Vector3(outwardDir.x, 0.0f, outwardDir.z).normalized;
        Vector3 right = new Vector3(-fwd.z, 0.0f, fwd.x);
        Color capCol = new Color(0.0f, 1.0f, 0.0f, 1.0f);

        int centerIdx = verts.Count;
        verts.Add(center);
        uv0.Add(Vector2.zero);
        uv1.Add(Vector2.zero);
        colors.Add(capCol);

        for (int s = 0; s <= segs; ++s)
        {
            float ang = -Mathf.PI * 0.5f + (s / (float)segs) * Mathf.PI;
            float cx = Mathf.Cos(ang);
            float sy = Mathf.Sin(ang);
            verts.Add(center + (fwd * cx + right * sy) * radius);
            uv0.Add(Vector2.zero);
            uv1.Add(new Vector2(cx, sy));
            colors.Add(capCol);
        }

        for (int s = 0; s < segs; ++s)
        {
            tris.Add(centerIdx);
            tris.Add(centerIdx + 1 + s);
            tris.Add(centerIdx + 2 + s);
        }
    }

    static void AddCornerPivotDot(
        List<Vector3> verts, List<Vector2> uv0, List<Vector2> uv1, List<Color> colors, List<int> tris,
        Vector3 center, float radius)
    {
        const int segs = 20;
        Color dotCol = new Color(0.0f, 0.0f, 1.0f, 1.0f);

        int centerIdx = verts.Count;
        verts.Add(center);
        uv0.Add(Vector2.zero);
        uv1.Add(Vector2.zero);
        colors.Add(dotCol);

        for (int s = 0; s <= segs; ++s)
        {
            float ang = (s / (float)segs) * Mathf.PI * 2.0f;
            float cx = Mathf.Cos(ang);
            float sy = Mathf.Sin(ang);
            verts.Add(center + new Vector3(cx * radius, 0.0f, sy * radius));
            uv0.Add(Vector2.zero);
            uv1.Add(new Vector2(cx, sy));
            colors.Add(dotCol);
        }

        for (int s = 0; s < segs; ++s)
        {
            tris.Add(centerIdx);
            tris.Add(centerIdx + 2 + s);
            tris.Add(centerIdx + 1 + s);
        }
    }

    void CreateBackdrop()
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name = "NavCanvasBackdrop";
        UnityEngine.Object.Destroy(obj.GetComponent<Collider>());
        obj.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        obj.transform.localScale = new Vector3(460.0f, 460.0f, 1.0f);
        Renderer r = obj.GetComponent<Renderer>();
        r.sharedMaterial = CreateFloorMaterial(new Color(0.933f, 0.949f, 0.969f), null, 0.25f, 0.0f, 0.0f); // #EEF2F7
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = true;
        backdropTransform = obj.transform;
    }

    void CreateStartPin()
    {
        GameObject root = new GameObject("NavStartPin");
        startPinRoot = root.transform;

        // 双层错峰扩散波纹环（持续波状扩散，轻盈醒目不遮路）
        GameObject pulse1 = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(pulse1.GetComponent<Collider>());
        pulse1.transform.SetParent(startPinRoot, false);
        pulse1.transform.localPosition = new Vector3(0.0f, -0.01f, 0.0f);
        pulse1.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        startPulseMat = CreateMarkerPinMaterial(
            new Color(0.055f, 0.647f, 0.914f, 1.0f),
            new Color(0.145f, 0.388f, 0.922f, 1.0f),
            Color.white,
            new Color(0.055f, 0.350f, 0.800f, 0.25f),
            1.0f, 0.80f, 8);
        Renderer pr1 = pulse1.GetComponent<Renderer>();
        pr1.sharedMaterial = startPulseMat;
        pr1.shadowCastingMode = ShadowCastingMode.Off;
        pr1.receiveShadows = false;
        startPulseRing = pulse1.transform;

        GameObject pulse2 = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(pulse2.GetComponent<Collider>());
        pulse2.transform.SetParent(startPinRoot, false);
        pulse2.transform.localPosition = new Vector3(0.0f, 0.0f, 0.0f);
        pulse2.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        startPulseMat2 = CreateMarkerPinMaterial(
            new Color(0.145f, 0.388f, 0.922f, 1.0f),
            new Color(0.055f, 0.647f, 0.914f, 1.0f),
            Color.white,
            new Color(0.055f, 0.350f, 0.800f, 0.25f),
            1.0f, 0.80f, 9);
        Renderer pr2 = pulse2.GetComponent<Renderer>();
        pr2.sharedMaterial = startPulseMat2;
        pr2.shadowCastingMode = ShadowCastingMode.Off;
        pr2.receiveShadows = false;
        startPulseRing2 = pulse2.transform;

        // 中心镂空波心细环（非实心圆点）
        GameObject centerRing = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(centerRing.GetComponent<Collider>());
        centerRing.transform.SetParent(startPinRoot, false);
        centerRing.transform.localPosition = new Vector3(0.0f, 0.02f, 0.0f);
        centerRing.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        centerRing.transform.localScale = new Vector3(1.45f, 1.45f, 1.0f);
        Renderer cr = centerRing.GetComponent<Renderer>();
        cr.sharedMaterial = CreateMarkerPinMaterial(
            new Color(0.055f, 0.647f, 0.914f, 1.0f),
            new Color(0.145f, 0.388f, 0.922f, 1.0f),
            Color.white,
            new Color(0.055f, 0.455f, 0.863f, 0.20f),
            2.0f, 1.0f, 10);
        cr.shadowCastingMode = ShadowCastingMode.Off;
        cr.receiveShadows = false;

        root.SetActive(false);
    }

    void CreateDestBeacon()
    {
        GameObject root = new GameObject("NavDestBeacon");
        destBeaconRoot = root.transform;

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(ring.GetComponent<Collider>());
        ring.transform.SetParent(destBeaconRoot, false);
        ring.transform.localPosition = new Vector3(0.0f, -0.01f, 0.0f);
        ring.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        ring.transform.localScale = new Vector3(2.4f, 2.4f, 1.0f);
        destPulseMat = CreateMarkerPinMaterial(
            new Color(0.937f, 0.267f, 0.267f, 1.0f), // #EF4444
            new Color(0.863f, 0.149f, 0.149f, 1.0f),
            Color.white,
            new Color(0.863f, 0.149f, 0.149f, 0.25f),
            1.0f, 0.72f, 8);
        Renderer rr = ring.GetComponent<Renderer>();
        rr.sharedMaterial = destPulseMat;
        rr.shadowCastingMode = ShadowCastingMode.Off;
        rr.receiveShadows = false;
        destRing = ring.transform;

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(core.GetComponent<Collider>());
        core.transform.SetParent(destBeaconRoot, false);
        core.transform.localPosition = new Vector3(0.0f, 0.02f, 0.0f);
        core.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        core.transform.localScale = new Vector3(2.15f, 2.15f, 1.0f);
        Renderer cr = core.GetComponent<Renderer>();
        cr.sharedMaterial = CreateMarkerPinMaterial(
            new Color(0.973f, 0.443f, 0.443f, 1.0f), // #F87171 珊瑚红
            new Color(0.863f, 0.149f, 0.149f, 1.0f), // #DC2626 深红
            Color.white,
            new Color(0.863f, 0.149f, 0.149f, 0.32f),
            0.0f, 1.0f, 10);
        cr.shadowCastingMode = ShadowCastingMode.Off;
        cr.receiveShadows = false;

        root.SetActive(false);
    }

    void CreateDestOutline()
    {
        GameObject root = new GameObject("NavDestOutline");
        destOutlineRoot = root.transform;
        Material outlineMat = CreateSpriteMaterial(new Color(0.376f, 0.647f, 0.980f, 0.75f), null); // #60A5FA
        string[] names = { "EdgeN", "EdgeS", "EdgeE", "EdgeW" };
        for (int i = 0; i < names.Length; ++i)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = names[i];
            UnityEngine.Object.Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(destOutlineRoot, false);
            Renderer r = bar.GetComponent<Renderer>();
            r.sharedMaterial = outlineMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        root.SetActive(false);
    }

    void CreateDemoDot()
    {
        GameObject root = new GameObject("NavDemoDot");
        demoDotRoot = root.transform;

        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(halo.GetComponent<Collider>());
        halo.transform.SetParent(demoDotRoot, false);
        halo.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        halo.transform.localScale = new Vector3(1.85f, 1.85f, 1.0f);
        halo.GetComponent<Renderer>().sharedMaterial = CreateSpriteMaterial(new Color(0.145f, 0.388f, 0.922f, 0.35f), ringTexture);

        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.Destroy(dot.GetComponent<Collider>());
        dot.transform.SetParent(demoDotRoot, false);
        dot.transform.localScale = new Vector3(0.95f, 0.95f, 0.95f);
        dot.GetComponent<Renderer>().sharedMaterial = CreateSpriteMaterial(new Color(0.114f, 0.306f, 0.847f, 1.0f), null);

        root.SetActive(false);
    }

    void CreateTransitRing()
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name = "NavTransitRing";
        UnityEngine.Object.Destroy(obj.GetComponent<Collider>());
        obj.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        obj.GetComponent<Renderer>().sharedMaterial = CreateSpriteMaterial(new Color(0.145f, 0.388f, 0.922f, 0.85f), ringTexture);
        obj.SetActive(false);
        transitRingRoot = obj.transform;
    }

    void CreateRibbon()
    {
        GameObject obj = new GameObject("NavRouteRibbon");
        ribbonFilter = obj.AddComponent<MeshFilter>();
        ribbonRenderer = obj.AddComponent<MeshRenderer>();
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavRouteRibbon", "Custom/NavRouteRibbon");
        if (s != null)
        {
            ribbonMaterial = new Material(s);
            ribbonMaterial.SetFloat("_TotalHalfW", 0.62f);
            ribbonMaterial.SetFloat("_ChevronPeriod", 4.6f);
            ribbonMaterial.SetFloat("_ScrollSpeed", 1.65f);
            ownedMaterials.Add(ribbonMaterial);
        }
        else
        {
            ribbonMaterial = CreateSpriteMaterial(new Color(0.180f, 0.486f, 0.965f, 1.0f), null);
        }
        ribbonRenderer.sharedMaterial = ribbonMaterial;
        ribbonRenderer.shadowCastingMode = ShadowCastingMode.Off;
        ribbonRenderer.receiveShadows = false;
        ribbonRenderer.enabled = false;
    }

    Texture2D CreateRingTexture()
    {
        const int size = 96;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                float dx = (x + 0.5f) / size * 2.0f - 1.0f;
                float dy = (y + 0.5f) / size * 2.0f - 1.0f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = 0.0f;
                if (r > 0.58f && r < 0.96f) a = Mathf.Clamp01(1.0f - Mathf.Abs(r - 0.77f) / 0.19f);
                else if (r <= 0.58f) a = 0.14f * (1.0f - r / 0.58f);
                tex.SetPixel(x, y, new Color(1.0f, 1.0f, 1.0f, a));
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateDotTexture()
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color blue = new Color(0.290f, 0.537f, 0.953f, 1.0f); // #4A89F3 风格 A 柔和钴蓝
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                float dx = (x + 0.5f) / size * 2.0f - 1.0f;
                float dy = (y + 0.5f) / size * 2.0f - 1.0f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r < 0.56f)
                {
                    float t = Mathf.Clamp01((r - 0.50f) / 0.06f);
                    tex.SetPixel(x, y, Color.Lerp(blue, Color.white, t));
                }
                else if (r < 0.86f)
                {
                    float a = Mathf.Clamp01((0.86f - r) / 0.06f);
                    tex.SetPixel(x, y, new Color(1.0f, 1.0f, 1.0f, a));
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }
        tex.Apply();
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateArchGridTexture()
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 4;
        Color baseC = Color.white;
        Color lineC = new Color(0.84f, 0.87f, 0.92f, 1.0f);
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                bool isLine = x <= 1 || y <= 1;
                tex.SetPixel(x, y, isLine ? lineC : baseC);
            }
        }
        tex.Apply(true);
        ownedTextures.Add(tex);
        return tex;
    }

    Texture2D CreateStairTreadTexture()
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 4;
        for (int y = 0; y < size; ++y)
        {
            float band = (y % 32) / 32.0f;
            float shade = band < 0.16f ? 0.68f : Mathf.Lerp(0.95f, 0.84f, band);
            Color c = new Color(shade, shade + 0.01f, shade + 0.03f, 1.0f);
            for (int x = 0; x < size; ++x) tex.SetPixel(x, y, c);
        }
        tex.Apply(true);
        ownedTextures.Add(tex);
        return tex;
    }

    static Shader LoadBuiltinOrResourceShader(string resourcePath, string shaderName)
    {
        Shader s = Resources.Load<Shader>(resourcePath);
        if (s != null) return s;
        return Shader.Find(shaderName);
    }

    Material CreateWallMaterial(Color topColor, Color sideColor, float aoStrength)
    {
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavArchWall", "Custom/NavArchWall");
        Material mat;
        if (s != null)
        {
            mat = new Material(s);
            mat.SetColor("_TopColor", topColor);
            mat.SetColor("_SideColor", sideColor);
            mat.SetFloat("_AoStrength", aoStrength);
        }
        else
        {
            mat = CreateFallbackMatte(topColor);
        }
        ownedMaterials.Add(mat);
        return mat;
    }

    Material CreateFloorMaterial(Color color, Texture2D detailTex, float tileScale, float texStrength, float patternMode)
    {
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavArchFloor", "Custom/NavArchFloor");
        Material mat;
        if (s != null)
        {
            mat = new Material(s);
            mat.SetColor("_Color", color);
            if (detailTex != null) mat.SetTexture("_MainTex", detailTex);
            mat.SetFloat("_TileScale", tileScale);
            mat.SetFloat("_TexStrength", texStrength);
            mat.SetFloat("_PatternMode", patternMode);
        }
        else
        {
            mat = CreateFallbackMatte(color);
        }
        ownedMaterials.Add(mat);
        return mat;
    }

    static Material CreateFallbackMatte(Color color)
    {
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavArchFloor", "Standard");
        if (s == null) s = LoadBuiltinOrResourceShader("Shaders/NavSpriteOverlay", "Sprites/Default");
        Material mat = new Material(s);
        mat.color = color;
        StripSpecular(mat);
        return mat;
    }

    static void StripSpecular(Material mat)
    {
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.0f);
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0.0f);
        if (mat.HasProperty("_GlossyReflections")) mat.SetFloat("_GlossyReflections", 0.0f);
        mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        mat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
    }

    Material CreateMarkerPinMaterial(
        Color coreColor, Color coreEdgeColor, Color ringColor, Color shadowColor,
        float mode, float opacity, int renderQueueOffset)
    {
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavMarkerPin", "Custom/NavMarkerPin");
        if (s != null)
        {
            Material mat = new Material(s);
            mat.SetColor("_CoreColor", coreColor);
            mat.SetColor("_CoreEdgeColor", coreEdgeColor);
            mat.SetColor("_RingColor", ringColor);
            mat.SetColor("_ShadowColor", shadowColor);
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_Opacity", opacity);
            mat.renderQueue = 3000 + renderQueueOffset;
            ownedMaterials.Add(mat);
            return mat;
        }
        return CreateSpriteMaterial(coreColor, mode > 0.5f ? ringTexture : dotTexture);
    }

    Material CreateSpriteMaterial(Color color, Texture2D tex, bool allowScroll = false)
    {
        Shader s = LoadBuiltinOrResourceShader("Shaders/NavSpriteOverlay", allowScroll ? "Unlit/Transparent" : "Sprites/Default");
        if (s == null) s = Shader.Find("Sprites/Default");
        if (s == null) s = LoadBuiltinOrResourceShader("Shaders/NavArchFloor", "Standard");
        Material mat = new Material(s);
        mat.color = color;
        if (tex != null) mat.mainTexture = tex;
        ownedMaterials.Add(mat);
        return mat;
    }
}
