using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class BuildingFloorMerger
{
    // 本文件同时承担两个合并场景：4F-8F（塔楼）与 1F-3F（裙楼）。
    // 两者不能合到一个场景里：1F-3F 与 4F 以上的导视图不是同一套像素位置
    // （4F 的楼梯/电梯井整体在 1F 以东约 130 px），合并只会把 Link 连到错的位置。
    // 先各做各的，等实测确认两套图纸的平移量后再谈跨 3F-4F。
    static string ScenePath = "Assets/Scenes/Floor45678.unity";
    static int[] Floors = { 4, 5, 6, 7, 8 };
    static float[] FloorY = { 14.4f, 19.2f, 24.0f, 28.8f, 33.6f };
    static int LowestIndex = 0;
    static int HighestIndex = 4;
    // 跨层验收的起终点（图纸像素坐标），必须在最低层与最高层各自有 NavMesh。
    static float CrossStartX = 1257.5f;
    static float CrossStartY = 1077.5f;
    static float CrossEndX = 1253.5f;
    static float CrossEndY = 1079.5f;
    static float CameraSize = 44.0f;
    static string Tag = "FLOOR45678";
    static bool AlignLowerFloors = false;
    const float LowerFloorScale = 1.0225f;
    const float LowerFloorOffsetX = 18.3282f;
    const float LowerFloorOffsetZ = 0.2420f;

    // 跨层代价 = Link 两端欧氏距离 × 下面的系数，单位就是米。
    // 电梯需计入候梯与进出时间，单层（4.8 m）按等效 28.8 m 平地折算（系数 6.0）；
    // 楼梯爬升体力消耗更高，按电梯的 2 倍折算（系数 12.0，单层等效 57.6 m），避免同层或跨层出现无意义借道。
    // 这两个值同时作为 Unity OffMeshLink.costOverride 使用：Unity 的 costOverride
    // 本身就是「乘以两端欧氏距离」的乘数，所以两侧现在语义一致。
    const float StairsFactor = 12.0f;
    const float ElevatorFactor = 6.0f;

    [MenuItem("Nav/Build 4+5+6+7+8F Merged")]
    public static void BuildMerged()
    {
        ScenePath = "Assets/Scenes/Floor45678.unity";
        Floors = new[] { 4, 5, 6, 7, 8 };
        FloorY = new[] { 14.4f, 19.2f, 24.0f, 28.8f, 33.6f };
        LowestIndex = 0;
        HighestIndex = 4;
        CrossStartX = 1257.5f;
        CrossStartY = 1077.5f;
        CrossEndX = 1253.5f;
        CrossEndY = 1079.5f;
        CameraSize = 44.0f;
        Tag = "FLOOR45678";
        AlignLowerFloors = false;
        RunFromMenu();
    }

    [MenuItem("Nav/Build 1+2+3F Merged")]
    public static void BuildMerged123()
    {
        ScenePath = "Assets/Scenes/Floor123.unity";
        Floors = new[] { 1, 2, 3 };
        FloorY = new[] { 0.0f, 4.8f, 9.6f };
        LowestIndex = 0;
        HighestIndex = 2;
        // 1F 的 1 号电梯口 → 3F 的 2 号电梯口：两点只能在电梯井里上下，
        // 平面直连走不通，路径必然经过 1F→2F→3F 两次楼层变化。
        CrossStartX = 1036.0f;
        CrossStartY = 995.0f;
        CrossEndX = 1072.0f;
        CrossEndY = 1175.0f;
        CameraSize = 90.0f;
        Tag = "FLOOR123";
        AlignLowerFloors = false;
        RunFromMenu();
    }

    [MenuItem("Nav/Build 1-8F Merged")]
    public static void BuildMerged1To8()
    {
        ScenePath = "Assets/Scenes/Floor12345678.unity";
        Floors = new[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        FloorY = new[] { 0.0f, 4.8f, 9.6f, 14.4f, 19.2f, 24.0f, 28.8f, 33.6f };
        LowestIndex = 0;
        HighestIndex = 7;
        CrossStartX = 1036.0f;
        CrossStartY = 995.0f;
        CrossEndX = 1253.5f;
        CrossEndY = 1079.5f;
        CameraSize = 90.0f;
        Tag = "FLOOR12345678";
        AlignLowerFloors = true;
        RunFromMenu();
    }

    static void RunFromMenu()
    {
        if (!Build(out string report))
        {
            Debug.LogError(report);
            return;
        }

        Debug.Log(report);
    }

    static void RunAndExit()
    {
        if (!Build(out string report))
        {
            Debug.Log(report);
            EditorApplication.Exit(1);
        }

        Debug.Log(report);
        EditorApplication.Exit(0);
    }

    static bool Build(out string report)
    {
        string failTag = Tag + "_FAIL";
        string okTag = Tag + "_OK";
        report = failTag;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Shader shader = Shader.Find("Standard");
        if (shader == null)
        {
            report = failTag + " Standard shader not found";
            return false;
        }

        Material wallMaterial = new Material(shader);
        wallMaterial.color = new Color(0.55f, 0.55f, 0.55f);

        List<BuildingFloorBuilder.Landing> landings = new List<BuildingFloorBuilder.Landing>();
        int rooms = 0;
        int doors = 0;
        for (int f = 0; f < Floors.Length; ++f)
        {
            BuildingFloorBuilder.FloorSpec spec = BuildingFloorBuilder.Spec(Floors[f]);
            if (!BuildingFloorBuilder.LoadMask(spec, out byte[] mask, out int maskWidth, out string loadError))
            {
                report = failTag + " " + loadError;
                return false;
            }

            BuildingFloorBuilder.PunchServiceDoors(mask, maskWidth, spec);

            GameObject root = new GameObject("Floor" + spec.Name);
            BuildingFloorBuilder.FloorGeometry geo = BuildingFloorBuilder.BuildGeometry(root, shader, spec, mask, maskWidth);
            BuildingFloorBuilder.BuildWalls(root.transform, wallMaterial, spec, geo);
            if (AlignLowerFloors && Floors[f] <= 3)
            {
                root.transform.localScale = new Vector3(LowerFloorScale, 1.0f, LowerFloorScale);
                root.transform.position = new Vector3(LowerFloorOffsetX, 0.0f, LowerFloorOffsetZ);
                for (int i = 0; i < geo.Landings.Count; ++i)
                {
                    BuildingFloorBuilder.Landing landing = geo.Landings[i];
                    landing.Position = new Vector3(
                        LowerFloorScale * landing.Position.x + LowerFloorOffsetX,
                        landing.Position.y,
                        LowerFloorScale * landing.Position.z + LowerFloorOffsetZ);
                    geo.Landings[i] = landing;
                }
            }
            rooms += geo.Rooms.Length;
            doors += geo.Doors;
            landings.AddRange(geo.Landings);
        }

        for (int f = 0; f < Floors.Length; ++f)
        {
            GameObject probe = GameObject.Find("Floor" + Floors[f].ToString(CultureInfo.InvariantCulture));
            int kids = 0;
            int marks = 0;
            if (probe != null)
            {
                kids = probe.transform.childCount;
                for (int c = 0; c < kids; ++c)
                {
                    if (probe.transform.GetChild(c).name.StartsWith("Landing_"))
                    {
                        ++marks;
                    }
                }
            }

            Debug.Log("probe floor " + Floors[f] + " found=" + (probe != null) + " children=" + kids + " landings=" + marks);
        }

        BuildingFloorBuilder.CreateLight();

        // 合并场景给一个能同时看见各层的俯视相机 + 跨层演示界面。
        // 楼层是实心叠放的，相机必须停在"本层墙顶之上、上层楼板之下"（墙高 2.5，层高 4.8），
        // 否则俯视只能看到最高一层。
        const float DemoCameraHeight = 4.3f;
        Camera camera = BuildingFloorBuilder.CreateLookDownCamera(FloorY[0], DemoCameraHeight);
        camera.orthographicSize = CameraSize;
        camera.farClipPlane = 400.0f;
        GameObject demo = new GameObject("NavDemo");
        NavDemoController controller = demo.AddComponent<NavDemoController>();
        controller.baseFloorY = FloorY[0];
        controller.baseFloor = Floors[0];
        controller.floorCount = Floors.Length;
        controller.floorNumber = Floors[0];
        controller.orthographicSize = CameraSize;
        controller.cameraHeightAboveFloor = DemoCameraHeight;
        controller.alignLowerFloors = AlignLowerFloors;

        int links = AddLinks(landings, out string linkProblem);
        if (linkProblem != null)
        {
            report = failTag + " " + linkProblem;
            return false;
        }

        if (!BuildingFloorBuilder.ApplySceneAgentSettings(out string agentProblem))
        {
            report = failTag + " " + agentProblem;
            return false;
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        UnityEditor.AI.NavMeshBuilder.BuildNavMesh();

        NavMeshSurface surface = demo.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();

        // 合并场景烘焙后逐个复查落点：单层烘焙时落点在自己那层的 NavMesh 上，
        // 但合并后每层都实心叠放，下层落点若被上层楼板盖住，这里会立刻暴露成 -1。
        float worst = 0.0f;
        for (int i = 0; i < landings.Count; ++i)
        {
            BuildingFloorBuilder.Landing probe = landings[i];
            float offset = NavMesh.SamplePosition(probe.Position, out NavMeshHit probeHit, 2.0f, NavMesh.AllAreas)
                ? Vector3.Distance(probe.Position, probeHit.position)
                : -1.0f;
            if (offset > worst)
            {
                worst = offset;
            }

            Debug.Log("landing probe " + probe.Key + "_F" + probe.Floor.ToString(CultureInfo.InvariantCulture) +
                " offset=" + offset.ToString("0.00", CultureInfo.InvariantCulture));
        }

        if (worst < 0.0f)
        {
            report = failTag + " a landing fell off the merged NavMesh";
            return false;
        }

        Vector3 start = new Vector3(BuildingFloorBuilder.PX(CrossStartX), FloorY[LowestIndex] + 0.2f, BuildingFloorBuilder.PZ(CrossStartY));
        if (AlignLowerFloors && Floors[LowestIndex] <= 3)
        {
            start.x = LowerFloorScale * start.x + LowerFloorOffsetX;
            start.z = LowerFloorScale * start.z + LowerFloorOffsetZ;
        }
        Vector3 end = new Vector3(BuildingFloorBuilder.PX(CrossEndX), FloorY[HighestIndex] + 0.2f, BuildingFloorBuilder.PZ(CrossEndY));
        if (!NavMesh.SamplePosition(start, out NavMeshHit startHit, 2.0f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(end, out NavMeshHit endHit, 2.0f, NavMesh.AllAreas))
        {
            report = failTag + " SamplePosition missed a cross floor landing";
            return false;
        }

        NavMeshPath path = new NavMeshPath();
        if (!NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, path) ||
            path.status != NavMeshPathStatus.PathComplete || path.corners.Length < 2)
        {
            report = failTag + " CalculatePath did not return a complete cross floor path";
            return false;
        }

        int count = NavCore.SimplifyPath(path.corners, out Vector3[] simplified, out float lengthMeters);
        if (count < 2)
        {
            report = failTag + " nav_simplify_path returned " + count.ToString(CultureInfo.InvariantCulture);
            return false;
        }

        // 楼层变化必须在原始折线上数，不能在简化后的折线上数：
        // 电梯井是竖直的，5F→6F→7F→8F 三段完全共线，Douglas–Peucker 会把
        // 中间的 6F、7F 端点一并抹掉，简化结果只剩一条竖直段，层数就数不出来了。
        int expectedChanges = HighestIndex - LowestIndex;
        int floorChanges = 0;
        int previousFloor = NavCore.FloorOf(path.corners[0].y, FloorY[0], FloorY[1] - FloorY[0]);
        int[] visited = new int[Floors.Length];
        for (int i = 0; i < path.corners.Length; ++i)
        {
            int floor = NavCore.FloorOf(path.corners[i].y, FloorY[0], FloorY[1] - FloorY[0]);
            if (floor >= 0 && floor < visited.Length)
            {
                visited[floor] = 1;
            }

            if (floor != previousFloor)
            {
                ++floorChanges;
                previousFloor = floor;
            }
        }

        if (floorChanges != expectedChanges)
        {
            report = failTag + " the cross floor path changes floor " +
                floorChanges.ToString(CultureInfo.InvariantCulture) + " time(s), expected " +
                expectedChanges.ToString(CultureInfo.InvariantCulture) + " (" +
                path.corners.Length.ToString(CultureInfo.InvariantCulture) + " raw corners)";
            return false;
        }

        for (int i = LowestIndex; i <= HighestIndex; ++i)
        {
            if (visited[i] == 0)
            {
                report = failTag + " the cross floor path never reaches floor " +
                    Floors[i].ToString(CultureInfo.InvariantCulture);
                return false;
            }
        }

        float vertical = FloorY[HighestIndex] - FloorY[LowestIndex];
        if (lengthMeters < vertical || lengthMeters > 260.0f)
        {
            report = failTag + " cross floor length " +
                lengthMeters.ToString("0.00", CultureInfo.InvariantCulture) + " m is outside " +
                vertical.ToString("0.00", CultureInfo.InvariantCulture) + "..260";
            return false;
        }

        for (int i = 0; i < path.corners.Length; ++i)
        {
            int floor = NavCore.FloorOf(path.corners[i].y, FloorY[0], FloorY[1] - FloorY[0]);
            if (floor < LowestIndex || floor > HighestIndex)
            {
                report = failTag + " path point left the stacked floors at y=" +
                    path.corners[i].y.ToString("0.00", CultureInfo.InvariantCulture);
                return false;
            }
        }

        float elevatorCostM = PlanLength(landings, Floors[LowestIndex], Floors[HighestIndex], NavCore.LinkElevator);
        float stairsCostM = PlanLength(landings, Floors[LowestIndex], Floors[HighestIndex], NavCore.LinkStairs);
        // 代价现在有真实量纲（米），所以可以按比值校验，而不是只比大小：
        // 楼梯必须比电梯贵，但不能贵到离谱（比值应落在 1.5–4.0 之间）。
        float costRatio = elevatorCostM > 0.0f ? stairsCostM / elevatorCostM : 0.0f;
        if (elevatorCostM <= 0.0f || stairsCostM <= 0.0f || costRatio < 1.5f || costRatio > 4.0f)
        {
            report = failTag + " nav_plan_route preference check failed: elevator_cost_m=" +
                elevatorCostM.ToString("0.00", CultureInfo.InvariantCulture) + " stairs_cost_m=" +
                stairsCostM.ToString("0.00", CultureInfo.InvariantCulture) + " ratio=" +
                costRatio.ToString("0.00", CultureInfo.InvariantCulture);
            return false;
        }

        DrawPath(simplified);
        EditorSceneManager.SaveScene(scene, ScenePath);

        StringBuilder text = new StringBuilder();
        text.Append(okTag + " points=");
        text.Append(count.ToString(CultureInfo.InvariantCulture));
        text.Append(" raw=");
        text.Append(path.corners.Length.ToString(CultureInfo.InvariantCulture));
        text.Append(" length_m=");
        text.Append(lengthMeters.ToString("0.00", CultureInfo.InvariantCulture));
        text.Append(" rooms=");
        text.Append(rooms.ToString(CultureInfo.InvariantCulture));
        text.Append(" doors=");
        text.Append(doors.ToString(CultureInfo.InvariantCulture));
        text.Append(" links=");
        text.Append(links.ToString(CultureInfo.InvariantCulture));
        text.Append(" landings=");
        text.Append(landings.Count.ToString(CultureInfo.InvariantCulture));
        text.Append(" floor_changes=");
        text.Append(floorChanges.ToString(CultureInfo.InvariantCulture));
        text.Append(" stairs_cost_m=");
        text.Append(stairsCostM.ToString("0.00", CultureInfo.InvariantCulture));
        text.Append(" elevator_cost_m=");
        text.Append(elevatorCostM.ToString("0.00", CultureInfo.InvariantCulture));
        text.Append(" cost_ratio=");
        text.Append(costRatio.ToString("0.00", CultureInfo.InvariantCulture));
        for (int i = 0; i < simplified.Length; ++i)
        {
            text.Append("\n  ");
            text.Append(simplified[i].x.ToString("0.000", CultureInfo.InvariantCulture) + " " +
                simplified[i].y.ToString("0.000", CultureInfo.InvariantCulture) + " " +
                simplified[i].z.ToString("0.000", CultureInfo.InvariantCulture));
        }

        report = text.ToString();
        return true;
    }

    static int AddLinks(List<BuildingFloorBuilder.Landing> landings, out string problem)
    {
        problem = null;
        int made = 0;
        for (int i = 0; i < landings.Count; ++i)
        {
            for (int j = 0; j < landings.Count; ++j)
            {
                BuildingFloorBuilder.Landing a = landings[i];
                BuildingFloorBuilder.Landing b = landings[j];
                if (a.Kind != b.Kind || a.Key != b.Key || b.Floor != a.Floor + 1)
                {
                    continue;
                }

                GameObject start = FindMarker(a);
                GameObject end = FindMarker(b);
                if (start == null || end == null)
                {
                    problem = "landing marker missing for " + a.Key;
                    return 0;
                }

                int jumpArea = NavMesh.GetAreaFromName("Jump");
                if (jumpArea <= 0) jumpArea = 2;
                GameObject holder = new GameObject("Link_" + a.Key + "_" + a.Floor + "_" + b.Floor);
                OffMeshLink link = holder.AddComponent<OffMeshLink>();
                link.startTransform = start.transform;
                link.endTransform = end.transform;
                link.area = jumpArea;
                link.costOverride = a.Kind == 0 ? StairsFactor : ElevatorFactor;
                link.biDirectional = true;
                ++made;
            }
        }

        if (made == 0)
        {
            problem = "no off mesh link was created";
        }

        return made;
    }

    static GameObject FindMarker(BuildingFloorBuilder.Landing landing)
    {
        return GameObject.Find("Landing_" + landing.Key + "_F" + landing.Floor.ToString(CultureInfo.InvariantCulture));
    }

    static Vector3 FindLanding(List<BuildingFloorBuilder.Landing> landings, string key, int floor)
    {
        for (int i = 0; i < landings.Count; ++i)
        {
            if (landings[i].Key == key && landings[i].Floor == floor)
            {
                return landings[i].Position;
            }
        }

        return new Vector3(0.0f, -1000.0f, 0.0f);
    }

    // 返回的是「步行等效距离」（米），不是层数 × 常量。
    static float PlanLength(List<BuildingFloorBuilder.Landing> landings, int from, int to, int prefer)
    {
        List<NavCore.NavFloorLink> links = new List<NavCore.NavFloorLink>();
        for (int i = 0; i < landings.Count; ++i)
        {
            for (int j = 0; j < landings.Count; ++j)
            {
                if (landings[i].Kind != landings[j].Kind || landings[i].Key != landings[j].Key)
                {
                    continue;
                }

                if (landings[j].Floor != landings[i].Floor + 1)
                {
                    continue;
                }

                // 每段 Link 的代价按两端落点的真实欧氏距离算：层高 4.8 m 的电梯段
                // 约 4.8 m，楼梯段还要叠加落点之间的水平偏移。
                float span = Vector3.Distance(landings[i].Position, landings[j].Position);
                links.Add(new NavCore.NavFloorLink
                {
                    kind = landings[i].Kind,
                    fromFloor = FloorIndex(landings[i].Floor),
                    toFloor = FloorIndex(landings[j].Floor),
                    costM = Mathf.Max(span, 0.01f) * (landings[i].Kind == 0 ? StairsFactor : ElevatorFactor),
                });
            }
        }

        NavCore.PlanRoute(links.ToArray(), Floors.Length, FloorIndex(from), FloorIndex(to), prefer, out float meters);
        return meters;
    }

    static int FloorIndex(int floor)
    {
        for (int i = 0; i < Floors.Length; ++i)
        {
            if (Floors[i] == floor)
            {
                return i;
            }
        }

        return -1;
    }

    static void DrawPath(Vector3[] points)
    {
        GameObject lineObject = new GameObject("PathLine");
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = 0.35f;
        line.endWidth = 0.35f;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            Material material = new Material(shader);
            material.color = new Color(0.1f, 0.35f, 0.85f);
            line.sharedMaterial = material;
        }
    }
}
