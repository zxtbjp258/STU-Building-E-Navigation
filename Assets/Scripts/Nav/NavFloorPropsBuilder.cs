using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class NavFloorPropsBuilder
{
    const float BuilderScale = 0.144f;
    const float BuilderOriginX = 617.0f;
    const float BuilderOriginY = 1365.0f;

    struct LandingPoint
    {
        public string Key;
        public Vector3 Position;
    }

    struct ShaftSpec
    {
        public Bounds Bounds;
        public Vector3 DefaultFrontDir;
    }

    static readonly RectInt[] Floor1ShaftRects =
    {
        new RectInt(1053, 973, 49, 39),  // S_NE
        new RectInt(1021, 1149, 17, 33), // S_Core（仅左半部分为电梯井，右半为等待区）
        new RectInt(1050, 322, 54, 44),  // N_NE
        new RectInt(1023, 497, 14, 33),  // N_Core（仅左半部分为电梯井，右半为等待区）
    };

    static readonly RectInt[] Floor2ShaftRects =
    {
        new RectInt(1084, 972, 17, 39),  // S_NE
        new RectInt(1022, 1141, 19, 34), // S_Core（仅左半部分为电梯井，右半为等待区）
        new RectInt(1084, 320, 22, 41),  // N_NE
        new RectInt(1021, 490, 20, 43),  // N_Core（仅左半部分为电梯井，右半为等待区）
    };

    static readonly RectInt[] Floor3ShaftRects =
    {
        new RectInt(1083, 985, 21, 41),  // S_NE
        new RectInt(1022, 1156, 19, 41), // S_Core（仅左半部分为电梯井，右半为等待区）
        new RectInt(1080, 335, 21, 38),  // N_NE
        new RectInt(1022, 503, 20, 43),  // N_Core（仅左半部分为电梯井，右半为等待区）
    };

    readonly Dictionary<int, GameObject> floorPropRoots = new Dictionary<int, GameObject>();
    readonly List<Material> ownedMaterials = new List<Material>();
    readonly List<Texture2D> ownedTextures = new List<Texture2D>();
    readonly List<Renderer> hiddenShaftRenderers = new List<Renderer>();

    Material matShaftWall;
    Material matCabBody;
    Material matElevDoor;
    Material matElevSeam;
    Material matElevBlue;
    Material matElevBadge;
    Texture2D elevatorBadgeTex;

    public void BuildAllFloors(int minFloor, float baseFloorY, float floorHeight)
    {
        EnsureMaterials();

        for (int f = 1; f <= 10; ++f)
        {
            GameObject floorObj = GameObject.Find("Floor" + f);
            if (floorObj == null) continue;

            GameObject propRoot = new GameObject("NavProps_F" + f);
            floorPropRoots[f] = propRoot;
            Transform rootTf = propRoot.transform;
            float floorY = baseFloorY + (f - minFloor) * floorHeight;

            List<LandingPoint> elevLandings = new List<LandingPoint>();
            List<ShaftSpec> shafts = new List<ShaftSpec>();

            Transform floorTf = floorObj.transform;
            for (int i = 0; i < floorTf.childCount; ++i)
            {
                Transform child = floorTf.GetChild(i);
                string n = child.name;

                if (n.StartsWith("Landing_Elevator", StringComparison.OrdinalIgnoreCase))
                {
                    int fPos = n.LastIndexOf("_F", StringComparison.Ordinal);
                    string key = fPos > 8 ? n.Substring(8, fPos - 8) : n.Substring(8);
                    elevLandings.Add(new LandingPoint { Key = key, Position = child.position });
                    continue;
                }

                if (n.StartsWith("ElevatorShaft", StringComparison.OrdinalIgnoreCase))
                {
                    Renderer r = child.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.enabled = false;
                        hiddenShaftRenderers.Add(r);
                        Bounds sb = r.bounds;
                        Vector3 defFront = Vector3.left;
                        // 兼容尚未重新烘焙的 4F-8F 宽井道：上楼梯下电梯结构仅左半为电梯井，右半为等待区
                        if (sb.size.x > 5.0f)
                        {
                            float halfW = sb.size.x * 0.47f;
                            sb = new Bounds(
                                new Vector3(sb.min.x + halfW * 0.5f, sb.center.y, sb.center.z),
                                new Vector3(halfW, sb.size.y, sb.size.z));
                            defFront = Vector3.right;
                        }
                        shafts.Add(new ShaftSpec { Bounds = sb, DefaultFrontDir = defFront });
                    }
                }
            }

            // 1F-3F 原场景未建井道体块：根据原导视图实测井道矩形在真实井腔内补建统一剖面电梯
            if (shafts.Count == 0 && f >= 1 && f <= 3)
            {
                RectInt[] rects = f == 1 ? Floor1ShaftRects : (f == 2 ? Floor2ShaftRects : Floor3ShaftRects);
                for (int i = 0; i < rects.Length; ++i)
                {
                    Vector3 defFront = (f == 1 && i % 2 == 0)
                        ? Vector3.forward
                        : ((i % 2 == 0) ? Vector3.left : Vector3.right);
                    Bounds wb = PixelRectToWorldBounds(floorTf, rects[i], floorY);
                    shafts.Add(new ShaftSpec { Bounds = wb, DefaultFrontDir = defFront });
                }
            }

            for (int i = 0; i < shafts.Count; ++i)
            {
                BuildCutawayElevator(rootTf, shafts[i], elevLandings, floorY);
            }
        }
    }

    public void SetViewedFloor(int viewFloor)
    {
        foreach (var kv in floorPropRoots)
        {
            if (kv.Value != null)
            {
                kv.Value.SetActive(kv.Key == viewFloor);
            }
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < hiddenShaftRenderers.Count; ++i)
        {
            if (hiddenShaftRenderers[i] != null)
            {
                hiddenShaftRenderers[i].enabled = true;
            }
        }
        hiddenShaftRenderers.Clear();

        foreach (var kv in floorPropRoots)
        {
            if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
        }
        floorPropRoots.Clear();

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

    static Bounds PixelRectToWorldBounds(Transform floorTf, RectInt r, float floorY)
    {
        float x0 = (r.xMin - BuilderOriginX) * BuilderScale;
        float x1 = (r.xMax - BuilderOriginX) * BuilderScale;
        float z0 = (BuilderOriginY - r.yMax) * BuilderScale;
        float z1 = (BuilderOriginY - r.yMin) * BuilderScale;

        Vector3 wp0 = floorTf.TransformPoint(new Vector3(x0, 0.0f, z0));
        Vector3 wp1 = floorTf.TransformPoint(new Vector3(x1, 0.0f, z1));
        Vector3 center = new Vector3((wp0.x + wp1.x) * 0.5f, floorY + 1.225f, (wp0.z + wp1.z) * 0.5f);
        Vector3 size = new Vector3(Mathf.Abs(wp1.x - wp0.x), 2.45f, Mathf.Abs(wp1.z - wp0.z));
        return new Bounds(center, size);
    }

    void BuildCutawayElevator(Transform parent, ShaftSpec spec, List<LandingPoint> elevLandings, float floorY)
    {
        Bounds b = spec.Bounds;
        if (b.size.x < 0.8f || b.size.z < 0.8f) return;

        Vector3 frontDir = spec.DefaultFrontDir;
        float bestDist = 8.0f;
        for (int j = 0; j < elevLandings.Count; ++j)
        {
            float d = Vector2.Distance(
                new Vector2(b.center.x, b.center.z),
                new Vector2(elevLandings[j].Position.x, elevLandings[j].Position.z));
            if (d < bestDist)
            {
                bestDist = d;
                frontDir = ResolveWallFaceDirection(b, elevLandings[j].Position);
            }
        }

        bool normalIsX = Mathf.Abs(frontDir.x) > 0.5f;
        Vector3 sideAxis = normalIsX ? Vector3.forward : Vector3.right;
        float depth = normalIsX ? b.size.x : b.size.z;
        float width = normalIsX ? b.size.z : b.size.x;
        float wallT = Mathf.Clamp(Mathf.Min(width, depth) * 0.10f, 0.12f, 0.20f);
        const float shaftH = 2.45f;
        const float doorH = 2.02f;

        Vector3 baseCenter = new Vector3(b.center.x, floorY, b.center.z);

        // 1. 剖面井道三面外墙（后墙 + 左右侧墙，顶缘与本层墙体融合）
        Vector3 backPos = baseCenter - frontDir * (depth * 0.5f - wallT * 0.5f);
        backPos.y = floorY + shaftH * 0.5f;
        AddPropBox(parent, backPos, MakeFaceSize(normalIsX, wallT, shaftH, width), matShaftWall, true);

        float sideLen = Mathf.Max(0.3f, depth - wallT);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 sidePos = baseCenter + frontDir * (wallT * 0.5f) + sideAxis * (s * (width * 0.5f - wallT * 0.5f));
            sidePos.y = floorY + shaftH * 0.5f;
            AddPropBox(parent, sidePos, MakeFaceSize(normalIsX, sideLen, shaftH, wallT), matShaftWall, true);
        }

        // 2. 走廊侧门框立柱 + 门楣横梁 + 苹果蓝楼层指示条
        float innerW = Mathf.Max(0.4f, width - wallT * 2.0f);
        float doorW = Mathf.Clamp(innerW * 0.72f, 0.85f, 1.85f);
        float jambW = (innerW - doorW) * 0.5f;
        float frontWallDist = depth * 0.5f - wallT * 0.5f;

        if (jambW > 0.03f)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 jambPos = baseCenter + frontDir * frontWallDist + sideAxis * (s * (doorW * 0.5f + jambW * 0.5f));
                jambPos.y = floorY + doorH * 0.5f;
                AddPropBox(parent, jambPos, MakeFaceSize(normalIsX, wallT, doorH, jambW), matShaftWall, true);
            }
        }

        float headerH = shaftH - doorH;
        Vector3 headerPos = baseCenter + frontDir * frontWallDist;
        headerPos.y = floorY + doorH + headerH * 0.5f;
        AddPropBox(parent, headerPos, MakeFaceSize(normalIsX, wallT, headerH, innerW), matShaftWall, true);

        Vector3 indicatorPos = baseCenter + frontDir * (depth * 0.5f + 0.015f);
        indicatorPos.y = floorY + doorH + headerH * 0.5f;
        AddPropBox(parent, indicatorPos, MakeFaceSize(normalIsX, 0.04f, 0.11f, Mathf.Min(doorW * 0.55f, 1.15f)), matElevBlue, false);

        // 3. 内凹银灰金属双开电梯门 + 深灰中缝
        Vector3 doorPos = baseCenter + frontDir * (depth * 0.5f - wallT * 0.55f);
        doorPos.y = floorY + doorH * 0.5f;
        AddPropBox(parent, doorPos, MakeFaceSize(normalIsX, 0.05f, doorH, doorW), matElevDoor, false);
        AddPropBox(parent, doorPos + frontDir * 0.018f, MakeFaceSize(normalIsX, 0.035f, doorH, 0.045f), matElevSeam, false);

        // 4. 井腔内部下沉式微缩轿厢（低于井口 0.63m，保留真实井道阴影与深度）+ 顶面清晰 ▲▼ 标志
        float carW = Mathf.Max(0.55f, innerW - 0.18f);
        float carD = Mathf.Max(0.55f, depth - wallT * 2.2f - 0.14f);
        const float carH = 1.82f;
        Vector3 carPos = baseCenter - frontDir * (wallT * 0.10f);
        carPos.y = floorY + carH * 0.5f;
        AddPropBox(parent, carPos, MakeFaceSize(normalIsX, carD, carH, carW), matCabBody, true);

        float badgeSize = Mathf.Clamp(Mathf.Min(carW, carD) * 0.82f, 0.90f, 1.85f);
        AddTopBadgeQuad(parent, new Vector3(carPos.x, floorY + carH + 0.02f, carPos.z), badgeSize);
    }

    static Vector3 ResolveWallFaceDirection(Bounds b, Vector3 targetPos)
    {
        float dx = targetPos.x - b.center.x;
        float dz = targetPos.z - b.center.z;
        float nx = Mathf.Abs(dx) / Mathf.Max(b.size.x * 0.5f, 0.1f);
        float nz = Mathf.Abs(dz) / Mathf.Max(b.size.z * 0.5f, 0.1f);
        if (nx >= nz)
        {
            return dx >= 0.0f ? Vector3.right : Vector3.left;
        }
        return dz >= 0.0f ? Vector3.forward : Vector3.back;
    }

    static Vector3 MakeFaceSize(bool normalIsX, float normalThick, float height, float widthAlongFace)
    {
        return normalIsX
            ? new Vector3(normalThick, height, widthAlongFace)
            : new Vector3(widthAlongFace, height, normalThick);
    }

    void AddPropBox(Transform parent, Vector3 worldCenter, Vector3 size, Material mat, bool castShadow)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(parent, false);
        box.transform.position = worldCenter;
        box.transform.localScale = size;
        Renderer r = box.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        r.receiveShadows = true;
    }

    void AddTopBadgeQuad(Transform parent, Vector3 worldCenter, float size)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        quad.transform.position = worldCenter;
        quad.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        quad.transform.localScale = new Vector3(size, size, 1.0f);
        Renderer r = quad.GetComponent<Renderer>();
        r.sharedMaterial = matElevBadge;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void EnsureMaterials()
    {
        if (matShaftWall != null) return;

        matShaftWall = CreateWallMat(new Color(0.290f, 0.337f, 0.400f), new Color(0.863f, 0.890f, 0.925f), 0.16f);
        matCabBody = CreateWallMat(new Color(0.796f, 0.835f, 0.882f), new Color(0.580f, 0.639f, 0.722f), 0.14f);
        matElevDoor = CreateFloorMat(new Color(0.886f, 0.910f, 0.941f));
        matElevSeam = CreateFloorMat(new Color(0.278f, 0.333f, 0.412f));
        matElevBlue = CreateFloorMat(new Color(0.145f, 0.388f, 0.922f));

        elevatorBadgeTex = CreateElevatorBadgeTexture();
        Shader spriteShader = Resources.Load<Shader>("Shaders/NavSpriteOverlay");
        if (spriteShader == null) spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader == null) spriteShader = Resources.Load<Shader>("Shaders/NavArchFloor");
        matElevBadge = new Material(spriteShader);
        matElevBadge.color = Color.white;
        matElevBadge.mainTexture = elevatorBadgeTex;
        ownedMaterials.Add(matElevBadge);
    }

    Texture2D CreateElevatorBadgeTexture()
    {
        const int s = 128;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 4;

        Color bg = new Color(0.922f, 0.945f, 0.973f, 1.0f);   // #EBF1F8
        Color blue = new Color(0.145f, 0.388f, 0.922f, 1.0f); // #2563EB

        for (int y = 0; y < s; ++y)
        {
            float py = (y + 0.5f) / s;
            for (int x = 0; x < s; ++x)
            {
                float px = (x + 0.5f) / s;
                bool border = px < 0.08f || px > 0.92f || py < 0.08f || py > 0.92f;
                bool upTri = py >= 0.54f && py <= 0.79f && Mathf.Abs(px - 0.5f) <= (0.79f - py) * 0.78f;
                bool dnTri = py >= 0.21f && py <= 0.46f && Mathf.Abs(px - 0.5f) <= (py - 0.21f) * 0.78f;
                tex.SetPixel(x, y, (border || upTri || dnTri) ? blue : bg);
            }
        }
        tex.Apply(true);
        ownedTextures.Add(tex);
        return tex;
    }

    Material CreateWallMat(Color topColor, Color sideColor, float ao)
    {
        Shader s = Resources.Load<Shader>("Shaders/NavArchWall");
        if (s == null) s = Shader.Find("Custom/NavArchWall");
        Material mat = new Material(s != null ? s : Shader.Find("Standard"));
        if (s != null)
        {
            mat.SetColor("_TopColor", topColor);
            mat.SetColor("_SideColor", sideColor);
            mat.SetFloat("_AoStrength", ao);
        }
        else
        {
            mat.color = topColor;
        }
        ownedMaterials.Add(mat);
        return mat;
    }

    Material CreateFloorMat(Color color)
    {
        Shader s = Resources.Load<Shader>("Shaders/NavArchFloor");
        if (s == null) s = Shader.Find("Custom/NavArchFloor");
        Material mat = new Material(s != null ? s : Shader.Find("Standard"));
        if (s != null)
        {
            mat.SetColor("_Color", color);
            mat.SetFloat("_TexStrength", 0.0f);
        }
        else
        {
            mat.color = color;
        }
        ownedMaterials.Add(mat);
        return mat;
    }
}
