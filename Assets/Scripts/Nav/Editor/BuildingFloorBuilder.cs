using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Unity.AI.Navigation;

public static class BuildingFloorBuilder
{
    const float Scale = 0.144f;
    const float OriginX = 617f;
    const float OriginY = 1365f;
    static float FloorY = 24.0f;
    const float DoorGrow = 0.15f;
    const int MinDoorPixels = 5;
    const int MinDoorWidth = 11;
    const int MaxDoorPixels = 21;
    const int MergeGapPixels = 6;
    const int MaxNeighborGapPixels = 8;
    const int ServiceDoorY0 = 1112;
    const int ServiceDoorY1 = 1122;
    const float AgentRadius = 0.45f;
    const float AgentHeight = 1.8f;
    const float AgentSlope = 45.0f;
    const float AgentClimb = 0.35f;
    // 掩膜窗口按楼层给出（见 FloorSpec.Mask），这里只是当前生效的副本。
    static int MaskX0 = 810;
    static int MaskY0 = 870;
    static int MaskX1 = 1310;
    static int MaskY1 = 1370;
    static string ScenePath = "Assets/Scenes/Floor6.unity";

    internal struct DoorSpan
    {
        public string Room;
        public int Side;
        public int First, Last;
        public RectInt Bridge;
    }

    internal struct Landing
    {
        public string Key;
        public int Kind;
        public int Floor;
        public Vector3 Position;
    }

    internal struct ExtraStairLanding
    {
        public string Key;
        public Vector2Int Point;
    }

    internal struct Room
    {
        public string Name;
        public int X0, X1, Y0, Y1;
        public bool Stair;
        public bool NoWalls;
        public bool ForceDoor;

        // 图纸上四面封死、没有功能入口的技术房间（例如 5F 北塔东南角那间）。
        // 既不建门，也不参与可达性验收，更不会出现在房间列表里。
        public bool Sealed;

        // 图纸上有楼梯图形、但本层不纳入导航的楼梯房（例如 4F/5F 北塔右下角那部）：
        // 四面照常砌墙，楼板不参与烘焙，不建门，不生成落点，不产生跨层 Link。
        public bool Unreachable;
        public Color Color;
    }

    // Interior rectangles measured off the 6F wayfinding drawing (2022 edition conv 7).
    static Room[] BuildRooms6()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color lab = new Color(0.98f, 0.86f, 0.20f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color utility = new Color(0.93f, 0.40f, 0.58f);

        return new Room[]
        {
            // Step 3: Gray stairs
            new Room { Name = "StairsNorthWest", X0 = 822, X1 = 885, Y0 = 887, Y1 = 953, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast", X0 = 1162, X1 = 1223, Y0 = 887, Y1 = 953, Stair = true, Color = stair },
            new Room { Name = "StairsEastCore", X0 = 1160, X1 = 1199, Y0 = 1090, Y1 = 1154, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest", X0 = 887, X1 = 952, Y0 = 1223, Y1 = 1262, Stair = true, Color = stair },

            // Step 4: Restrooms
            new Room { Name = "RestroomNorthWest", X0 = 934, X1 = 997, Y0 = 887, Y1 = 951, Color = wet },
            new Room { Name = "RestroomNorthEast", X0 = 1228, X1 = 1289, Y0 = 888, Y1 = 951, Color = wet },
            new Room { Name = "RestroomSouth", X0 = 956, X1 = 1061, Y0 = 1223, Y1 = 1263, Color = wet },

            // Step 5: Numbered rooms & boiling water room
            new Room { Name = "Room616", X0 = 890, X1 = 930, Y0 = 887, Y1 = 950, Color = room },
            new Room { Name = "Room617", X0 = 1001, X1 = 1158, Y0 = 887, Y1 = 950, Color = lab },
            new Room { Name = "Room613", X0 = 889, X1 = 953, Y0 = 977, Y1 = 1016, Color = room },
            new Room { Name = "Room612", X0 = 957, X1 = 988, Y0 = 977, Y1 = 1016, Color = room },
            new Room { Name = "Room611", X0 = 992, X1 = 1020, Y0 = 977, Y1 = 1016, Color = room },
            new Room { Name = "Room610", X0 = 1024, X1 = 1088, Y0 = 977, Y1 = 1016, Color = room },
            new Room { Name = "Room609", X0 = 1092, X1 = 1158, Y0 = 977, Y1 = 1016, Color = lab },
            new Room { Name = "Room614", X0 = 843, X1 = 932, Y0 = 1022, Y1 = 1131, Color = room },
            new Room { Name = "Room615", X0 = 843, X1 = 933, Y0 = 1136, Y1 = 1182, Color = room },
            new Room { Name = "Room601", X0 = 1226, X1 = 1288, Y0 = 1023, Y1 = 1131, Color = lab },
            new Room { Name = "Room602", X0 = 1226, X1 = 1288, Y0 = 1136, Y1 = 1219, Color = lab },
            new Room { Name = "Room608", X0 = 1066, X1 = 1088, Y0 = 1223, Y1 = 1261, ForceDoor = true, Color = room },
            new Room { Name = "BoilingWater6", X0 = 1160, X1 = 1178, Y0 = 1223, Y1 = 1261, Color = utility },
            new Room { Name = "Room603", X0 = 1226, X1 = 1260, Y0 = 1223, Y1 = 1261, Color = room },
            new Room { Name = "Room604", X0 = 1265, X1 = 1290, Y0 = 1223, Y1 = 1261, Color = room },
            new Room { Name = "Room607", X0 = 825, X1 = 1020, Y0 = 1291, Y1 = 1354, Color = room },
            new Room { Name = "Room606", X0 = 1025, X1 = 1088, Y0 = 1291, Y1 = 1354, Color = room },
            new Room { Name = "Room605", X0 = 1093, X1 = 1288, Y0 = 1291, Y1 = 1354, Color = room },
        };
    }

    // Interior rectangles measured off the 7F wayfinding drawing (2022 edition).
    static Room[] BuildRooms7()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color lab = new Color(0.98f, 0.86f, 0.20f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);

        return new Room[]
        {
            new Room { Name = "StairsNorthWest7", X0 = 821, X1 = 883, Y0 = 887, Y1 = 952, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast7", X0 = 1161, X1 = 1222, Y0 = 887, Y1 = 952, Stair = true, Color = stair },
            new Room { Name = "StairsEastCore7", X0 = 1161, X1 = 1199, Y0 = 1088, Y1 = 1152, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest7", X0 = 889, X1 = 951, Y0 = 1224, Y1 = 1261, Stair = true, Color = stair },
            new Room { Name = "StairsSouthEast7", X0 = 1181, X1 = 1288, Y0 = 1291, Y1 = 1354, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthWest7", X0 = 933, X1 = 994, Y0 = 887, Y1 = 952, Color = wet },
            new Room { Name = "RestroomNorthEast7", X0 = 1227, X1 = 1288, Y0 = 887, Y1 = 952, Color = wet },
            new Room { Name = "RestroomSouth7", X0 = 956, X1 = 1058, Y0 = 1224, Y1 = 1263, Color = wet },
            new Room { Name = "Room716", X0 = 887, X1 = 928, Y0 = 887, Y1 = 951, Color = room },
            new Room { Name = "Room717", X0 = 1023, X1 = 1155, Y0 = 887, Y1 = 952, Color = room },
            new Room { Name = "Room713", X0 = 887, X1 = 953, Y0 = 979, Y1 = 1019, Color = room },
            new Room { Name = "Room712", X0 = 956, X1 = 985, Y0 = 978, Y1 = 1018, Color = room },
            new Room { Name = "Room711", X0 = 989, X1 = 1019, Y0 = 977, Y1 = 1018, Color = room },
            new Room { Name = "Room710", X0 = 1023, X1 = 1087, Y0 = 978, Y1 = 1018, Color = room },
            new Room { Name = "Room709", X0 = 1090, X1 = 1155, Y0 = 978, Y1 = 1018, Color = room },
            new Room { Name = "Room714", X0 = 841, X1 = 931, Y0 = 1023, Y1 = 1132, Color = room },
            new Room { Name = "Room715", X0 = 842, X1 = 932, Y0 = 1137, Y1 = 1182, Color = room },
            new Room { Name = "Room701", X0 = 1225, X1 = 1288, Y0 = 1022, Y1 = 1133, Color = lab },
            new Room { Name = "Room702", X0 = 1226, X1 = 1287, Y0 = 1137, Y1 = 1221, Color = lab },
            new Room { Name = "Room708", X0 = 1063, X1 = 1087, Y0 = 1224, Y1 = 1264, Color = room },
            new Room { Name = "Room703", X0 = 1226, X1 = 1258, Y0 = 1224, Y1 = 1264, Color = room },
            new Room { Name = "Room704", X0 = 1262, X1 = 1287, Y0 = 1224, Y1 = 1264, Color = room },
            new Room { Name = "Room707", X0 = 822, X1 = 1019, Y0 = 1292, Y1 = 1354, Color = room },
            new Room { Name = "Room706", X0 = 1023, X1 = 1071, Y0 = 1291, Y1 = 1354, Color = room },
            new Room { Name = "Room705", X0 = 1075, X1 = 1178, Y0 = 1291, Y1 = 1354, Color = room },
        };
    }

    // Interior rectangles measured off the 8F wayfinding drawing (2022 edition).
    static Room[] BuildRooms8()
    {
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color room = new Color(0.98f, 0.95f, 0.78f);

        return new Room[]
        {
            new Room { Name = "StairsNorthWest8", X0 = 818, X1 = 879, Y0 = 890, Y1 = 955, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast8", X0 = 1157, X1 = 1217, Y0 = 890, Y1 = 953, Stair = true, Color = stair },
            new Room { Name = "StairsEastCore8", X0 = 1159, X1 = 1194, Y0 = 1094, Y1 = 1154, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest8", X0 = 883, X1 = 948, Y0 = 1224, Y1 = 1263, Stair = true, Color = stair },
            new Room { Name = "StairsSouthEast8", X0 = 1179, X1 = 1198, Y0 = 1291, Y1 = 1354, Stair = true, Color = stair },

            new Room { Name = "RestroomNorthWest8", X0 = 929, X1 = 993, Y0 = 890, Y1 = 952, Color = wet },
            new Room { Name = "RestroomNorthEast8", X0 = 1221, X1 = 1285, Y0 = 890, Y1 = 952, Color = wet },
            new Room { Name = "RestroomSouth8", X0 = 953, X1 = 1055, Y0 = 1223, Y1 = 1263, Color = wet },

            new Room { Name = "Room816", X0 = 883, X1 = 924, Y0 = 889, Y1 = 951, Color = room },
            new Room { Name = "Room817", X0 = 997, X1 = 1152, Y0 = 889, Y1 = 951, Color = room },
            new Room { Name = "Room813", X0 = 895, X1 = 948, Y0 = 979, Y1 = 1022, Color = room },
            new Room { Name = "Room812", X0 = 952, X1 = 984, Y0 = 979, Y1 = 1021, Color = room },
            new Room { Name = "Room811", X0 = 987, X1 = 1018, Y0 = 980, Y1 = 1021, Color = room },
            new Room { Name = "Room810", X0 = 1022, X1 = 1085, Y0 = 980, Y1 = 1021, Color = room },
            new Room { Name = "Room809", X0 = 1089, X1 = 1153, Y0 = 980, Y1 = 1021, Color = room },
            new Room { Name = "Room814", X0 = 840, X1 = 928, Y0 = 1025, Y1 = 1132, Color = room },
            new Room { Name = "Room815", X0 = 839, X1 = 928, Y0 = 1136, Y1 = 1185, Color = room },
            new Room { Name = "Room801", X0 = 1223, X1 = 1286, Y0 = 1023, Y1 = 1106, Color = room },
            new Room { Name = "Room802", X0 = 1224, X1 = 1286, Y0 = 1138, Y1 = 1220, Color = room },
            new Room { Name = "Room808", X0 = 1060, X1 = 1084, Y0 = 1222, Y1 = 1262, Color = room },
            new Room { Name = "Room803", X0 = 1224, X1 = 1256, Y0 = 1224, Y1 = 1264, Color = room },
            new Room { Name = "Room804", X0 = 1260, X1 = 1286, Y0 = 1224, Y1 = 1264, Color = room },
            new Room { Name = "Room807", X0 = 818, X1 = 1016, Y0 = 1290, Y1 = 1354, Color = room },
            new Room { Name = "Room806", X0 = 1020, X1 = 1068, Y0 = 1290, Y1 = 1355, Color = room },
            new Room { Name = "Room805", X0 = 1073, X1 = 1175, Y0 = 1291, Y1 = 1355, Color = room },
        };
    }

    // Interior rectangles measured off the 1F wayfinding drawing (conv 2).
    // 1F 是地面层：南北塔之间是 y760-881 的大台阶广场，塔内以大厅 + 服务带为主，
    // 走廊比 4F 以上宽得多，门厅一带基本是敞开的连续空间。
    // 东侧还有四座独立小体量（图纸标 101/102/103/105），与主楼之间隔着室外广场，
    // 暂不纳入室内导航（没有连桥，单独铺楼板会造出一片无法验证的孤立地面）。
    // 注意：南塔里的 Room104 是主楼内的真房间（房号「104」在 x1217/y944），
    // 与东翼体量无关；东翼只有四块。
    static Room[] BuildRooms1()
    {
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color orange = new Color(0.96f, 0.71f, 0.40f);
        Color admin = new Color(0.72f, 0.97f, 0.38f);
        Color faculty = new Color(0.35f, 0.72f, 0.62f);
        Color seminar = new Color(0.95f, 0.70f, 0.80f);
        return new Room[]
        {
            // ---- 1F 灰色楼梯（11 处）----
            new Room { Name = "StairsNorthWestA1", X0 = 694, X1 = 755, Y0 = 233, Y1 = 302, Stair = true, Color = stair },
            new Room { Name = "StairsNorthNarrow1", X0 = 824, X1 = 886, Y0 = 237, Y1 = 297, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEastA1", X0 = 1019, X1 = 1081, Y0 = 230, Y1 = 300, Stair = true, Color = stair },
            new Room { Name = "StairsNorthMid1", X0 = 1021, X1 = 1060, Y0 = 436, Y1 = 494, Stair = true, Color = stair },
            new Room { Name = "StairsNorthSW1", X0 = 758, X1 = 821, Y0 = 560, Y1 = 603, Stair = true, Color = stair },
            new Room { Name = "StairsNorthSE1", X0 = 950, X1 = 1016, Y0 = 560, Y1 = 603, Stair = true, Color = stair },
            new Room { Name = "StairsNorthWest1", X0 = 694, X1 = 755, Y0 = 883, Y1 = 953, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast1", X0 = 1019, X1 = 1081, Y0 = 889, Y1 = 952, Stair = true, Color = stair },
            new Room { Name = "StairsSouthMid1", X0 = 1018, X1 = 1060, Y0 = 1089, Y1 = 1146, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest1", X0 = 758, X1 = 821, Y0 = 1210, Y1 = 1253, Stair = true, Color = stair },
            new Room { Name = "StairsSouthSE1", X0 = 955, X1 = 1020, Y0 = 1276, Y1 = 1340, Stair = true, Color = stair },

            // ---- 1F 厕所（青蓝色区域）----
            new Room { Name = "RestroomNorthWest1", X0 = 1084, X1 = 1149, Y0 = 236, Y1 = 302, Color = wet },
            new Room { Name = "RestroomNorthEast1", X0 = 759, X1 = 822, Y0 = 238, Y1 = 300, Color = wet },
            new Room { Name = "RestroomNorthMid1", X0 = 825, X1 = 886, Y0 = 560, Y1 = 603, Color = wet },
            new Room { Name = "RestroomNorthSW1", X0 = 1082, X1 = 1149, Y0 = 561, Y1 = 600, Color = wet },
            new Room { Name = "RestroomNorthSE1", X0 = 1084, X1 = 1146, Y0 = 889, Y1 = 952, Color = wet },
            new Room { Name = "RestroomSouthNW1", X0 = 801, X1 = 863, Y0 = 890, Y1 = 951, Color = wet },
            new Room { Name = "RestroomSouthNE1", X0 = 1082, X1 = 1149, Y0 = 1212, Y1 = 1253, Color = wet },
            new Room { Name = "RestroomSouthSW1", X0 = 825, X1 = 928, Y0 = 1214, Y1 = 1254, Color = wet },

            // ---- 1F 有房间号区域（101-135）----
            new Room { Name = "Room101", X0 = 1282, X1 = 1407, Y0 = 238, Y1 = 361, Color = room },
            new Room { Name = "Room102", X0 = 1325, X1 = 1424, Y0 = 499, Y1 = 623, Color = room },
            new Room { Name = "Room103", X0 = 1279, X1 = 1410, Y0 = 691, Y1 = 816, Color = room },
            new Room { Name = "Room104", X0 = 1182, X1 = 1281, Y0 = 887, Y1 = 1013, Color = room },
            new Room { Name = "Room105", X0 = 1284, X1 = 1408, Y0 = 1148, Y1 = 1275, Color = room },
            new Room { Name = "Room106", X0 = 1216, X1 = 1268, Y0 = 1301, Y1 = 1338, Color = seminar },
            new Room { Name = "Room107", X0 = 1152, X1 = 1213, Y0 = 1301, Y1 = 1338, Color = room },
            new Room { Name = "Room108", X0 = 892, X1 = 953, Y0 = 1277, Y1 = 1359, Color = room },
            new Room { Name = "Room109", X0 = 804, X1 = 889, Y0 = 1277, Y1 = 1360, Color = room },
            new Room { Name = "Room110", X0 = 719, X1 = 801, Y0 = 1277, Y1 = 1360, Color = room },
            new Room { Name = "Room111", X0 = 653, X1 = 694, Y0 = 1278, Y1 = 1361, Color = seminar },
            new Room { Name = "Room113", X0 = 931, X1 = 956, Y0 = 1214, Y1 = 1252, Color = faculty },
            new Room { Name = "Room114", X0 = 959, X1 = 1017, Y0 = 1214, Y1 = 1253, Color = admin },
            new Room { Name = "Room115", X0 = 1084, X1 = 1148, Y0 = 1087, Y1 = 1145, Color = room },
            new Room { Name = "Room116", X0 = 1085, X1 = 1148, Y0 = 1148, Y1 = 1209, Color = room },
            new Room { Name = "Room117", X0 = 1152, X1 = 1215, Y0 = 1213, Y1 = 1274, Color = room },
            new Room { Name = "Room118", X0 = 955, X1 = 1020, Y0 = 975, Y1 = 1012, Color = room },
            new Room { Name = "Room119", X0 = 894, X1 = 952, Y0 = 975, Y1 = 1012, Color = room },
            new Room { Name = "Room120", X0 = 804, X1 = 891, Y0 = 975, Y1 = 1079, Color = room },
            new Room { Name = "Room121", X0 = 739, X1 = 800, Y0 = 975, Y1 = 1015, Color = room },
            new Room { Name = "Room122", X0 = 739, X1 = 800, Y0 = 1017, Y1 = 1080, Color = admin },
            new Room { Name = "Room123", X0 = 758, X1 = 797, Y0 = 889, Y1 = 951, Color = room },
            new Room { Name = "Room124", X0 = 867, X1 = 949, Y0 = 889, Y1 = 951, Color = room },
            new Room { Name = "Room125", X0 = 1082, X1 = 1149, Y0 = 531, Y1 = 558, Color = orange },
            new Room { Name = "Room126", X0 = 1085, X1 = 1150, Y0 = 626, Y1 = 691, Color = orange },
            new Room { Name = "Room127", X0 = 988, X1 = 1083, Y0 = 625, Y1 = 691, Color = room },
            new Room { Name = "Room128", X0 = 889, X1 = 985, Y0 = 625, Y1 = 692, Color = room },
            new Room { Name = "Room129", X0 = 805, X1 = 886, Y0 = 625, Y1 = 692, Color = orange },
            new Room { Name = "Room130", X0 = 718, X1 = 803, Y0 = 650, Y1 = 754, Color = room },
            new Room { Name = "Room131", X0 = 956, X1 = 1019, Y0 = 324, Y1 = 360, Color = room },
            new Room { Name = "Room132", X0 = 892, X1 = 954, Y0 = 324, Y1 = 361, Color = room },
            new Room { Name = "Room133", X0 = 804, X1 = 889, Y0 = 324, Y1 = 429, Color = room },
            new Room { Name = "Room134", X0 = 718, X1 = 802, Y0 = 325, Y1 = 429, Color = room },
            new Room { Name = "Room135", X0 = 789, X1 = 818, Y0 = 173, Y1 = 210, Color = room },
        };
    }

    // Interior rectangles measured off the 2F wayfinding drawing (conv 3).
    // 先建米色连廊、室外楼梯、一级墙，再逐层叠加灰色楼梯区与二级墙。
    static Room[] BuildRooms2()
    {
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color faculty = new Color(0.35f, 0.72f, 0.62f);
        Color seminar = new Color(0.95f, 0.70f, 0.80f);
        return new Room[]
        {
            // ---- 北塔楼梯（灰色区域）----
            new Room { Name = "StairsNorthWestA2", X0 = 694, X1 = 756, Y0 = 230, Y1 = 296, Stair = true, Color = stair },
            new Room { Name = "StairsNorthNarrow2", X0 = 821, X1 = 845, Y0 = 230, Y1 = 297, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEastA2", X0 = 1021, X1 = 1082, Y0 = 231, Y1 = 297, Stair = true, Color = stair },
            new Room { Name = "StairsNorthMid2", X0 = 1021, X1 = 1059, Y0 = 428, Y1 = 488, Stair = true, Color = stair },
            new Room { Name = "StairsNorthSW2", X0 = 757, X1 = 821, Y0 = 555, Y1 = 595, Stair = true, Color = stair },
            new Room { Name = "StairsNorthSE2", X0 = 951, X1 = 1016, Y0 = 556, Y1 = 595, Stair = true, Color = stair },

            // ---- 南塔楼梯（灰色区域）----
            new Room { Name = "StairsNorthWest2", X0 = 692, X1 = 758, Y0 = 884, Y1 = 948, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast2", X0 = 1021, X1 = 1082, Y0 = 883, Y1 = 948, Stair = true, Color = stair },
            new Room { Name = "StairsSouthMid2", X0 = 1021, X1 = 1058, Y0 = 1080, Y1 = 1141, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest2", X0 = 736, X1 = 821, Y0 = 1205, Y1 = 1247, Stair = true, Color = stair },
            new Room { Name = "StairsSouthSE2", X0 = 956, X1 = 975, Y0 = 1273, Y1 = 1338, Stair = true, Color = stair },

            // ---- 厕所（青蓝色区域）----
            new Room { Name = "RestroomNorthWest2", X0 = 758, X1 = 821, Y0 = 228, Y1 = 295, Color = wet },
            new Room { Name = "RestroomNorthEast2", X0 = 1084, X1 = 1148, Y0 = 229, Y1 = 297, Color = wet },
            new Room { Name = "RestroomNorthSW2", X0 = 823, X1 = 928, Y0 = 553, Y1 = 599, Color = wet },
            new Room { Name = "RestroomNorthSE2", X0 = 1082, X1 = 1148, Y0 = 554, Y1 = 597, Color = wet },
            new Room { Name = "RestroomSouthNW2", X0 = 801, X1 = 863, Y0 = 881, Y1 = 947, Color = wet },
            new Room { Name = "RestroomSouthNE2", X0 = 1084, X1 = 1154, Y0 = 881, Y1 = 947, Color = wet },
            new Room { Name = "RestroomSouthSW2", X0 = 823, X1 = 927, Y0 = 1204, Y1 = 1249, Color = wet },
            new Room { Name = "RestroomSouthSE2", X0 = 1082, X1 = 1149, Y0 = 1206, Y1 = 1247, Color = wet },

            // ---- 有房间号区域（201-230，原白色区域已启用改为黄色）----
            new Room { Name = "Room201", X0 = 1312, X1 = 1414, Y0 = 229, Y1 = 358, Color = room },
            new Room { Name = "Room202", X0 = 1279, X1 = 1409, Y0 = 688, Y1 = 784, Color = room },
            new Room { Name = "Room203", X0 = 1196, X1 = 1280, Y0 = 882, Y1 = 1011, Color = room },
            new Room { Name = "Room204", X0 = 1280, X1 = 1377, Y0 = 1142, Y1 = 1271, Color = room },
            new Room { Name = "Room208", X0 = 651, X1 = 714, Y0 = 1272, Y1 = 1359, Color = room },
            new Room { Name = "Room207", X0 = 717, X1 = 800, Y0 = 1273, Y1 = 1359, Color = room },
            new Room { Name = "Room206", X0 = 803, X1 = 889, Y0 = 1273, Y1 = 1359, Color = room },
            new Room { Name = "Room205", X0 = 892, X1 = 950, Y0 = 1273, Y1 = 1359, Color = room },
            new Room { Name = "Room209", X0 = 931, X1 = 985, Y0 = 1205, Y1 = 1247, Color = room },
            new Room { Name = "Room210", X0 = 988, X1 = 1016, Y0 = 1205, Y1 = 1247, Color = faculty },
            new Room { Name = "Room215", X0 = 715, X1 = 757, Y0 = 970, Y1 = 1013, Color = room },
            new Room { Name = "Room214", X0 = 760, X1 = 822, Y0 = 970, Y1 = 1013, Color = room },
            new Room { Name = "Room213", X0 = 825, X1 = 888, Y0 = 971, Y1 = 1013, Color = room },
            new Room { Name = "Room212", X0 = 891, X1 = 952, Y0 = 971, Y1 = 1013, Color = room },
            new Room { Name = "Room211", X0 = 954, X1 = 1018, Y0 = 970, Y1 = 1013, Color = room },
            new Room { Name = "Room216", X0 = 760, X1 = 799, Y0 = 882, Y1 = 946, Color = seminar },
            new Room { Name = "Room217", X0 = 867, X1 = 953, Y0 = 882, Y1 = 946, Color = room },
            new Room { Name = "Room218", X0 = 956, X1 = 1018, Y0 = 882, Y1 = 946, Color = room },
            new Room { Name = "Room223", X0 = 693, X1 = 757, Y0 = 621, Y1 = 685, Color = room },
            new Room { Name = "Room222", X0 = 760, X1 = 855, Y0 = 621, Y1 = 685, Color = room },
            new Room { Name = "Room221", X0 = 858, X1 = 952, Y0 = 621, Y1 = 685, Color = room },
            new Room { Name = "Room220", X0 = 954, X1 = 1050, Y0 = 621, Y1 = 685, Color = room },
            new Room { Name = "Room219", X0 = 1053, X1 = 1148, Y0 = 620, Y1 = 685, Color = room },
            new Room { Name = "Room224", X0 = 955, X1 = 1017, Y0 = 319, Y1 = 362, Color = room },
            new Room { Name = "Room225", X0 = 892, X1 = 952, Y0 = 319, Y1 = 362, Color = room },
            new Room { Name = "Room226", X0 = 858, X1 = 888, Y0 = 319, Y1 = 364, Color = faculty },
            new Room { Name = "Room227", X0 = 760, X1 = 822, Y0 = 319, Y1 = 361, Color = room },
            new Room { Name = "Room228", X0 = 715, X1 = 802, Y0 = 363, Y1 = 455, Color = room },
            new Room { Name = "Room229", X0 = 715, X1 = 802, Y0 = 459, Y1 = 552, Color = room },
            new Room { Name = "Room230", X0 = 651, X1 = 691, Y0 = 230, Y1 = 294, Color = seminar },
        };
    }

static Room[] BuildRooms3()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color teal = new Color(0.35f, 0.72f, 0.62f);
        Color green = new Color(0.72f, 0.97f, 0.38f);
        Color utility = new Color(0.93f, 0.40f, 0.58f);
        Color lab = new Color(0.98f, 0.94f, 0.20f);

        return new Room[]
        {
            new Room { Name = "StairsNorthWestA3", X0 = 693, X1 = 756, Y0 = 245, Y1 = 312, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEastA3", X0 = 1021, X1 = 1082, Y0 = 245, Y1 = 311, Stair = true, Color = stair },
            new Room { Name = "Shaft3", X0 = 1022, X1 = 1060, Y0 = 441, Y1 = 505, Stair = true, Sealed = true, Color = stair },
            new Room { Name = "StairsNorthSW3", X0 = 759, X1 = 822, Y0 = 570, Y1 = 609, Stair = true, Color = stair },
            new Room { Name = "StairsNorthSE3", X0 = 951, X1 = 1017, Y0 = 570, Y1 = 610, Stair = true, Color = stair },
            new Room { Name = "StairsNorthWest3", X0 = 694, X1 = 756, Y0 = 895, Y1 = 962, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast3", X0 = 1022, X1 = 1082, Y0 = 892, Y1 = 962, Stair = true, Color = stair },
            new Room { Name = "ShaftSouth3", X0 = 1021, X1 = 1058, Y0 = 1094, Y1 = 1155, Stair = true, Sealed = true, Color = stair },
            new Room { Name = "StairsSouthWest3", X0 = 735, X1 = 821, Y0 = 1222, Y1 = 1262, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthWest3", X0 = 760, X1 = 821, Y0 = 245, Y1 = 310, Color = wet },
            new Room { Name = "RestroomNorthCenter3", X0 = 1086, X1 = 1149, Y0 = 245, Y1 = 310, Color = wet },
            new Room { Name = "RestroomWest3", X0 = 825, X1 = 925, Y0 = 570, Y1 = 612, Color = wet },
            new Room { Name = "RestroomCenter3", X0 = 1084, X1 = 1151, Y0 = 571, Y1 = 610, Color = wet },
            new Room { Name = "RestroomSouthWest3", X0 = 805, X1 = 864, Y0 = 892, Y1 = 960, Color = wet },
            new Room { Name = "RestroomSouthCenter3", X0 = 1086, X1 = 1150, Y0 = 892, Y1 = 960, Color = wet },
            new Room { Name = "RestroomSouth3", X0 = 824, X1 = 926, Y0 = 1222, Y1 = 1264, Color = wet },
            new Room { Name = "RestroomSouthEast3", X0 = 1084, X1 = 1147, Y0 = 1222, Y1 = 1262, Color = wet },
            new Room { Name = "Room338", X0 = 824, X1 = 887, Y0 = 245, Y1 = 312, Color = room },
            new Room { Name = "Room339", X0 = 890, X1 = 953, Y0 = 245, Y1 = 312, Color = room },
            new Room { Name = "Room340", X0 = 956, X1 = 1018, Y0 = 245, Y1 = 311, Color = room },
            new Room { Name = "Room337", X0 = 759, X1 = 822, Y0 = 331, Y1 = 372, Color = teal },
            new Room { Name = "Room336", X0 = 825, X1 = 887, Y0 = 332, Y1 = 372, Color = room },
            new Room { Name = "Room335", X0 = 890, X1 = 953, Y0 = 330, Y1 = 372, Color = room },
            new Room { Name = "Room334", X0 = 956, X1 = 1016, Y0 = 330, Y1 = 372, Color = room },
            new Room { Name = "Room331", X0 = 1085, X1 = 1149, Y0 = 376, Y1 = 437, Color = room },
            new Room { Name = "Room332", X0 = 1085, X1 = 1149, Y0 = 440, Y1 = 503, Color = room },
            new Room { Name = "Room333", X0 = 1085, X1 = 1149, Y0 = 505, Y1 = 570, Color = room },
            new Room { Name = "BoilingWater3N", X0 = 1021, X1 = 1040, Y0 = 570, Y1 = 614, Color = utility },
            new Room { Name = "Room330", X0 = 694, X1 = 781, Y0 = 637, Y1 = 698, Color = room },
            new Room { Name = "Room329", X0 = 694, X1 = 781, Y0 = 702, Y1 = 762, Color = room },
            new Room { Name = "Room328", X0 = 694, X1 = 781, Y0 = 766, Y1 = 829, Color = room },
            new Room { Name = "Room327", X0 = 694, X1 = 781, Y0 = 833, Y1 = 891, Color = room },
            new Room { Name = "Room326", X0 = 803, X1 = 864, Y0 = 635, Y1 = 664, Color = green },
            new Room { Name = "Room325", X0 = 868, X1 = 952, Y0 = 634, Y1 = 699, Color = room },
            new Room { Name = "Room324", X0 = 955, X1 = 1017, Y0 = 636, Y1 = 699, Color = room },
            new Room { Name = "Room323", X0 = 1021, X1 = 1082, Y0 = 636, Y1 = 699, Color = room },
            new Room { Name = "Room322", X0 = 1086, X1 = 1152, Y0 = 636, Y1 = 699, Color = room },
            new Room { Name = "Room320", X0 = 867, X1 = 952, Y0 = 892, Y1 = 961, Color = room },
            new Room { Name = "Room321", X0 = 955, X1 = 1018, Y0 = 892, Y1 = 961, Color = room },
            new Room { Name = "Room319", X0 = 694, X1 = 715, Y0 = 983, Y1 = 1048, Color = teal },
            new Room { Name = "Room318", X0 = 718, X1 = 800, Y0 = 981, Y1 = 1048, Color = room },
            new Room { Name = "Room317", X0 = 889, X1 = 952, Y0 = 983, Y1 = 1026, Color = room },
            new Room { Name = "Room316", X0 = 955, X1 = 1018, Y0 = 983, Y1 = 1026, Color = room },
            new Room { Name = "BoilingWater3S", X0 = 1128, X1 = 1150, Y0 = 982, Y1 = 1027, Color = utility },
            new Room { Name = "Room312", X0 = 652, X1 = 715, Y0 = 1222, Y1 = 1263, Color = room },
            new Room { Name = "Room313", X0 = 927, X1 = 956, Y0 = 1222, Y1 = 1263, Color = room },
            new Room { Name = "Room314", X0 = 956, X1 = 988, Y0 = 1222, Y1 = 1263, Color = room },
            new Room { Name = "Room315", X0 = 988, X1 = 1016, Y0 = 1222, Y1 = 1263, Color = room },
            new Room { Name = "Room311", X0 = 652, X1 = 715, Y0 = 1284, Y1 = 1371, Color = room },
            new Room { Name = "Room310", X0 = 717, X1 = 800, Y0 = 1284, Y1 = 1371, Color = room },
            new Room { Name = "Room309", X0 = 803, X1 = 887, Y0 = 1284, Y1 = 1371, Color = room },
            new Room { Name = "Room308", X0 = 890, X1 = 952, Y0 = 1286, Y1 = 1371, Color = room },
            new Room { Name = "Room307", X0 = 956, X1 = 1017, Y0 = 1286, Y1 = 1371, Color = room },
            new Room { Name = "Room306", X0 = 1021, X1 = 1082, Y0 = 1286, Y1 = 1371, Color = room },
            new Room { Name = "Room305", X0 = 1086, X1 = 1147, Y0 = 1309, Y1 = 1371, Color = room },
            new Room { Name = "Room304", X0 = 1151, X1 = 1212, Y0 = 1309, Y1 = 1371, Color = room },
            new Room { Name = "Room303", X0 = 1216, X1 = 1270, Y0 = 1309, Y1 = 1371, Color = room },
            new Room { Name = "Room302", X0 = 1274, X1 = 1342, Y0 = 1309, Y1 = 1371, Color = room },
            new Room { Name = "Room301", X0 = 1346, X1 = 1382, Y0 = 1309, Y1 = 1371, Color = lab },
        };
    }

    // Interior rectangles measured off the 4F wayfinding drawing (conv 5).
    // 4F 是唯一把南北两塔连起来的楼层：南塔北墙开口 x901-917、北塔南墙开口 x823-840，
    // 中间由 x822-934 / y688-876 的一条米色连廊贯通，跨层 Link 的下楼再上楼就靠它。
    static Room[] BuildRooms4()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color utility = new Color(0.93f, 0.40f, 0.58f);
        Color pink = new Color(0.98f, 0.76f, 0.88f);
        Color teal = new Color(0.33f, 0.73f, 0.63f);
        Color green = new Color(0.72f, 0.97f, 0.38f);

        return new Room[]
        {
            // Step 3: Stairs
            new Room { Name = "StairsNorthWestA4", X0 = 824, X1 = 887, Y0 = 218, Y1 = 284, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEastA4", X0 = 1159, X1 = 1220, Y0 = 218, Y1 = 284, Stair = true, Color = stair },
            new Room { Name = "StairsEastCoreA4", X0 = 1159, X1 = 1196, Y0 = 420, Y1 = 484, Stair = true, Color = stair },
            new Room { Name = "StairsCenterNorthB4", X0 = 1087, X1 = 1154, Y0 = 550, Y1 = 591, Stair = true, Color = stair },
            new Room { Name = "StairsCenterNorth4", X0 = 888, X1 = 953, Y0 = 551, Y1 = 590, Stair = true, Color = stair },
            new Room { Name = "StairsNorthEast4", X0 = 1158, X1 = 1219, Y0 = 883, Y1 = 951, Stair = true, Color = stair },
            new Room { Name = "StairsNorthWest4", X0 = 823, X1 = 885, Y0 = 884, Y1 = 949, Stair = true, Color = stair },
            new Room { Name = "StairsEastCore4", X0 = 1157, X1 = 1194, Y0 = 1084, Y1 = 1150, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest4", X0 = 864, X1 = 952, Y0 = 1218, Y1 = 1258, Stair = true, Color = stair },
            new Room { Name = "StairsNorthLowerA4", X0 = 1181, X1 = 1287, Y0 = 618, Y1 = 680, Stair = true, Color = stair },

            // Step 4: Restrooms
            new Room { Name = "RestroomNorthWest4", X0 = 891, X1 = 954, Y0 = 218, Y1 = 285, Color = wet },
            new Room { Name = "RestroomNorthEast4", X0 = 1224, X1 = 1287, Y0 = 218, Y1 = 285, Color = wet },
            new Room { Name = "RestroomCenterNorth4", X0 = 958, X1 = 1059, Y0 = 550, Y1 = 593, Color = wet },
            new Room { Name = "RestroomEastD4", X0 = 1219, X1 = 1287, Y0 = 551, Y1 = 590, Color = wet },
            new Room { Name = "RestroomNorthWestS4", X0 = 934, X1 = 994, Y0 = 883, Y1 = 951, Color = wet },
            new Room { Name = "RestroomNorthEastS4", X0 = 1223, X1 = 1286, Y0 = 883, Y1 = 953, Color = wet },
            new Room { Name = "RestroomSouthS4", X0 = 956, X1 = 1059, Y0 = 1218, Y1 = 1261, Color = wet },

            // Step 5: Numbered & Functional Rooms
            new Room { Name = "Room427", X0 = 991, X1 = 1021, Y0 = 304, Y1 = 350, Color = teal },
            new Room { Name = "BoilingWater4N", X0 = 1262, X1 = 1287, Y0 = 304, Y1 = 348, Color = utility },
            new Room { Name = "Room429", X0 = 891, X1 = 953, Y0 = 305, Y1 = 350, Color = pink },
            new Room { Name = "Room419", X0 = 1218, X1 = 1287, Y0 = 351, Y1 = 448, Color = room },
            new Room { Name = "Room420", X0 = 1218, X1 = 1287, Y0 = 452, Y1 = 547, Color = room },
            new Room { Name = "Room422", X0 = 1002, X1 = 1087, Y0 = 614, Y1 = 680, Color = room },
            new Room { Name = "Room421", X0 = 1091, X1 = 1177, Y0 = 614, Y1 = 680, Color = room },
            new Room { Name = "Room417", X0 = 998, X1 = 1086, Y0 = 883, Y1 = 954, Color = room },
            new Room { Name = "Room418", X0 = 1089, X1 = 1154, Y0 = 883, Y1 = 954, Color = room },
            new Room { Name = "Room411", X0 = 1022, X1 = 1086, Y0 = 971, Y1 = 1017, Color = room },
            new Room { Name = "Room412", X0 = 988, X1 = 1018, Y0 = 972, Y1 = 1017, Color = teal },
            new Room { Name = "Room410", X0 = 1090, X1 = 1154, Y0 = 972, Y1 = 1017, Color = room },
            new Room { Name = "Room401", X0 = 1218, X1 = 1286, Y0 = 1019, Y1 = 1082, Color = room },
            new Room { Name = "Room415", X0 = 842, X1 = 932, Y0 = 1022, Y1 = 1113, Color = room },
            new Room { Name = "Room402", X0 = 1218, X1 = 1286, Y0 = 1085, Y1 = 1149, Color = room },
            new Room { Name = "Room416", X0 = 841, X1 = 932, Y0 = 1117, Y1 = 1179, Color = room },
            new Room { Name = "Room403", X0 = 1218, X1 = 1286, Y0 = 1152, Y1 = 1215, Color = room },
            new Room { Name = "Room409", X0 = 1063, X1 = 1087, Y0 = 1218, Y1 = 1259, Color = green },
            new Room { Name = "BoilingWater4S", X0 = 1156, X1 = 1175, Y0 = 1218, Y1 = 1259, Color = utility },
            new Room { Name = "Room408", X0 = 824, X1 = 1019, Y0 = 1280, Y1 = 1347, Color = room },
            new Room { Name = "Room406", X0 = 1090, X1 = 1286, Y0 = 1280, Y1 = 1347, Color = room },
            new Room { Name = "Room433", X0 = 958, X1 = 1022, Y0 = 218, Y1 = 282, Color = room },
            new Room { Name = "Room434", X0 = 1026, X1 = 1086, Y0 = 218, Y1 = 282, Color = room },
            new Room { Name = "Room435", X0 = 1090, X1 = 1155, Y0 = 218, Y1 = 283, Color = room },
            new Room { Name = "RoomNorthWestUpper4", X0 = 847, X1 = 888, Y0 = 309, Y1 = 349, Color = room },
            new Room { Name = "Room428", X0 = 957, X1 = 987, Y0 = 309, Y1 = 350, Color = room },
            new Room { Name = "Room426", X0 = 1026, X1 = 1087, Y0 = 309, Y1 = 350, Color = room },
            new Room { Name = "Room425", X0 = 1091, X1 = 1156, Y0 = 309, Y1 = 350, Color = room },
            new Room { Name = "Room430", X0 = 847, X1 = 933, Y0 = 353, Y1 = 447, Color = room },
            new Room { Name = "Room431", X0 = 845, X1 = 933, Y0 = 451, Y1 = 512, Color = room },
            new Room { Name = "Room432", X0 = 845, X1 = 889, Y0 = 516, Y1 = 548, Color = room },
            new Room { Name = "Room424", X0 = 844, X1 = 909, Y0 = 617, Y1 = 680, Color = room },
            new Room { Name = "Room423", X0 = 913, X1 = 998, Y0 = 617, Y1 = 680, Color = room },
            new Room { Name = "Room414", X0 = 890, X1 = 952, Y0 = 976, Y1 = 1017, Color = room },
            new Room { Name = "Room413", X0 = 956, X1 = 985, Y0 = 976, Y1 = 1017, Color = room },
            new Room { Name = "Room404", X0 = 1222, X1 = 1254, Y0 = 1219, Y1 = 1259, Color = room },
            new Room { Name = "Room405", X0 = 1258, X1 = 1286, Y0 = 1219, Y1 = 1259, Color = room },
            new Room { Name = "Room407", X0 = 1023, X1 = 1087, Y0 = 1285, Y1 = 1347, Color = room },
        };
    }

    // Interior rectangles measured off the 5F wayfinding drawing (conv 6).
    // 5F 只建南塔：501-519 与 6F/7F/8F 是同一体量、同一掩膜窗口，坐标整体比 6F 北移 2 px。
    // 北塔（520-536）是另一个体量，中间隔 198 px 天井，待单独补表后再合入。
    // 5F 北塔（520-536）。与南塔隔着 y690-876 的 198 px 天井，层内不连通，
    // 只能经 4F 的连廊换塔；楼梯命名必须与 4F 北塔的 StairsXxxA4 剥掉楼层号后一致。
    static Room[] BuildRooms5North()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color teal = new Color(0.35f, 0.72f, 0.62f);
        Color utility = new Color(0.93f, 0.40f, 0.58f);

        return new Room[]
        {
            new Room { Name = "StairsNorthWestA5", X0 = 821, X1 = 885, Y0 = 207, Y1 = 271, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthWestN5", X0 = 890, X1 = 953, Y0 = 208, Y1 = 271, Color = wet },
            new Room { Name = "StairsNorthEastA5", X0 = 1162, X1 = 1222, Y0 = 207, Y1 = 272, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthEastN5", X0 = 1229, X1 = 1290, Y0 = 208, Y1 = 271, Color = wet },
            new Room { Name = "StairsEastCoreA5", X0 = 1160, X1 = 1199, Y0 = 409, Y1 = 474, Stair = true, Color = stair },
            new Room { Name = "StairsCenterNorth5", X0 = 888, X1 = 952, Y0 = 543, Y1 = 584, Stair = true, Color = stair },
            new Room { Name = "RestroomCenterNorth5", X0 = 957, X1 = 1060, Y0 = 542, Y1 = 585, Color = wet },
            new Room { Name = "StairsCenterNorthB5", X0 = 1088, X1 = 1157, Y0 = 541, Y1 = 584, Stair = true, Color = stair },
            new Room { Name = "RestroomEastNorth5", X0 = 1226, X1 = 1289, Y0 = 544, Y1 = 584, Color = wet },
            new Room { Name = "StairsNorthLowerA5", X0 = 1182, X1 = 1202, Y0 = 640, Y1 = 673, Stair = true, Color = stair },
            new Room { Name = "Room534", X0 = 957, X1 = 1020, Y0 = 207, Y1 = 270, Color = room },
            new Room { Name = "Room535", X0 = 1025, X1 = 1089, Y0 = 207, Y1 = 270, Color = room },
            new Room { Name = "Room536", X0 = 1093, X1 = 1157, Y0 = 207, Y1 = 270, Color = room },
            new Room { Name = "Room530", X0 = 889, X1 = 953, Y0 = 297, Y1 = 340, Color = room },
            new Room { Name = "Room529", X0 = 957, X1 = 986, Y0 = 297, Y1 = 339, Color = room },
            new Room { Name = "Room528", X0 = 990, X1 = 1021, Y0 = 297, Y1 = 339, Color = room },
            new Room { Name = "Room527", X0 = 1025, X1 = 1089, Y0 = 297, Y1 = 339, Color = room },
            new Room { Name = "Room526", X0 = 1092, X1 = 1157, Y0 = 297, Y1 = 339, Color = room },
            new Room { Name = "Room531", X0 = 843, X1 = 932, Y0 = 344, Y1 = 438, Color = room },
            new Room { Name = "Room532", X0 = 843, X1 = 932, Y0 = 442, Y1 = 504, Color = room },
            new Room { Name = "Room533", X0 = 843, X1 = 883, Y0 = 509, Y1 = 538, Color = teal },
            new Room { Name = "Room520", X0 = 1227, X1 = 1290, Y0 = 342, Y1 = 440, Color = room },
            new Room { Name = "Room521", X0 = 1227, X1 = 1290, Y0 = 443, Y1 = 540, Color = room },
            new Room { Name = "BoilingWater5North", X0 = 1161, X1 = 1181, Y0 = 540, Y1 = 584, Color = utility },
            new Room { Name = "Room525", X0 = 822, X1 = 908, Y0 = 611, Y1 = 676, Color = room },
            new Room { Name = "Room524", X0 = 912, X1 = 998, Y0 = 611, Y1 = 675, Color = room },
            new Room { Name = "Room523", X0 = 1002, X1 = 1089, Y0 = 611, Y1 = 675, Color = room },
            new Room { Name = "Room522", X0 = 1092, X1 = 1179, Y0 = 611, Y1 = 674, Color = room },
        };
    }

    static Room[] BuildRooms5All()
    {
        Room[] south = BuildRooms5();
        Room[] north = BuildRooms5North();
        Room[] all = new Room[south.Length + north.Length];
        south.CopyTo(all, 0);
        north.CopyTo(all, south.Length);
        return all;
    }

    static Room[] BuildRooms5()
    {
        Color room = new Color(0.98f, 0.95f, 0.78f);
        Color stair = new Color(0.72f, 0.72f, 0.72f);
        Color wet = new Color(0.62f, 0.66f, 0.90f);
        Color pink = new Color(0.95f, 0.70f, 0.80f);
        Color teal = new Color(0.35f, 0.72f, 0.62f);
        Color utility = new Color(0.93f, 0.40f, 0.58f);

        return new Room[]
        {
            new Room { Name = "StairsNorthWest5", X0 = 822, X1 = 885, Y0 = 886, Y1 = 949, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthWest5", X0 = 933, X1 = 997, Y0 = 886, Y1 = 949, Color = wet },
            new Room { Name = "StairsNorthEast5", X0 = 1160, X1 = 1222, Y0 = 886, Y1 = 950, Stair = true, Color = stair },
            new Room { Name = "RestroomNorthEast5", X0 = 1227, X1 = 1291, Y0 = 886, Y1 = 950, Color = wet },
            new Room { Name = "StairsEastCore5", X0 = 1162, X1 = 1198, Y0 = 1089, Y1 = 1151, Stair = true, Color = stair },
            new Room { Name = "StairsSouthWest5", X0 = 886, X1 = 952, Y0 = 1221, Y1 = 1261, Stair = true, Color = stair },
            new Room { Name = "RestroomSouth5", X0 = 957, X1 = 1060, Y0 = 1221, Y1 = 1263, Color = wet },
            new Room { Name = "Room517", X0 = 888, X1 = 929, Y0 = 885, Y1 = 948, Color = pink },
            new Room { Name = "Room518", X0 = 1001, X1 = 1089, Y0 = 885, Y1 = 948, Color = room },
            new Room { Name = "Room519", X0 = 1092, X1 = 1157, Y0 = 885, Y1 = 948, Color = room },
            new Room { Name = "Room514", X0 = 888, X1 = 953, Y0 = 976, Y1 = 1017, Color = pink },
            new Room { Name = "Room513", X0 = 956, X1 = 989, Y0 = 976, Y1 = 1016, Color = room },
            new Room { Name = "Room512", X0 = 992, X1 = 1020, Y0 = 976, Y1 = 1016, Color = teal },
            new Room { Name = "Room511", X0 = 1024, X1 = 1089, Y0 = 975, Y1 = 1016, Color = room },
            new Room { Name = "Room510", X0 = 1092, X1 = 1157, Y0 = 975, Y1 = 1017, Color = room },
            new Room { Name = "Room515", X0 = 844, X1 = 933, Y0 = 1020, Y1 = 1115, Color = room },
            new Room { Name = "Room516", X0 = 843, X1 = 933, Y0 = 1119, Y1 = 1181, Color = room },
            new Room { Name = "Room501", X0 = 1226, X1 = 1291, Y0 = 1020, Y1 = 1083, Color = room },
            new Room { Name = "Room502", X0 = 1226, X1 = 1291, Y0 = 1086, Y1 = 1150, Color = room },
            new Room { Name = "Room503", X0 = 1226, X1 = 1291, Y0 = 1154, Y1 = 1217, Color = room },
            new Room { Name = "Room509", X0 = 1064, X1 = 1088, Y0 = 1220, Y1 = 1262, Color = room },
            new Room { Name = "BoilingWater5", X0 = 1160, X1 = 1180, Y0 = 1220, Y1 = 1262, Color = utility },
            new Room { Name = "Room504", X0 = 1227, X1 = 1260, Y0 = 1221, Y1 = 1262, Color = room },
            new Room { Name = "Room505", X0 = 1264, X1 = 1291, Y0 = 1221, Y1 = 1262, Color = room },
            new Room { Name = "Room508", X0 = 820, X1 = 1020, Y0 = 1288, Y1 = 1354, Color = room },
            new Room { Name = "Room507", X0 = 1023, X1 = 1089, Y0 = 1288, Y1 = 1353, Color = room },
            new Room { Name = "Room506", X0 = 1092, X1 = 1290, Y0 = 1287, Y1 = 1352, Color = room },
        };
    }

    // 6F and 7F share one drawing frame, so they share this corridor set and outline.
    static readonly RectInt[] Corridors =
    {
        new RectInt(823, 954, 1291 - 823, 975 - 954),
        new RectInt(823, 1267, 1291 - 823, 1287 - 1267),
        new RectInt(823, 975, 886 - 823, 1018 - 975),
        new RectInt(823, 1018, 841 - 823, 1187 - 1018),
        new RectInt(823, 1187, 886 - 823, 1216 - 1187),
        new RectInt(823, 1216, 864 - 823, 1267 - 1216),
        new RectInt(1204, 975, 1223 - 1204, 1267 - 975),
        new RectInt(1161, 977, 1204 - 1161, 1017 - 977),
    };

    static readonly RectInt Courtyard = new RectInt(939, 1025, 1198 - 939, 1217 - 1025);

    static readonly RectInt[] OuterWalls =
    {
        new RectInt(816, 880, 7, 1363 - 880),
        new RectInt(1291, 880, 6, 1363 - 880),
        new RectInt(816, 880, 1297 - 816, 7),
        new RectInt(816, 1356, 1297 - 816, 7),
    };

    // The 8F sheet is drawn 3 px west and 1 px south of the 7F sheet; shifting the
    // shared frame keeps every room-to-corridor gap in the 1..8 px door window.
    static RectInt[] ShiftedFrame(RectInt[] source)
    {
        RectInt[] shifted = new RectInt[source.Length];
        for (int i = 0; i < source.Length; ++i)
        {
            shifted[i] = new RectInt(source[i].xMin - 3, source[i].yMin + 1, source[i].width, source[i].height);
        }

        return shifted;
    }

    static readonly RectInt[] Corridors8 =
    {
        new RectInt(885, 1193, 46, 22),
        new RectInt(1092, 1222, 56, 42),
    };

    static readonly RectInt[] ExtraWalls8 =
    {
        new RectInt(1175, 925, 45, 2),
        new RectInt(835, 926, 47, 3),
        new RectInt(1207, 951, 14, 3),
        new RectInt(818, 952, 30, 3),
        new RectInt(871, 952, 11, 3),
        new RectInt(1153, 952, 33, 2),
        new RectInt(1159, 1155, 14, 1),
        new RectInt(1184, 1155, 14, 1),
        new RectInt(879, 1264, 73, 2),
        new RectInt(880, 890, 2, 65),
        new RectInt(882, 1224, 3, 12),
        new RectInt(882, 1257, 3, 9),
        new RectInt(949, 1223, 2, 43),
        new RectInt(1153, 889, 3, 65),
        new RectInt(1176, 1287, 2, 68),
        new RectInt(1196, 1093, 2, 62),
        new RectInt(1200, 1288, 2, 67),
        new RectInt(1218, 889, 2, 65),
    };

    static readonly RectInt[] IndoorCorridors8 =
    {
        new RectInt(1140, 952, 13, 3),
        new RectInt(1187, 954, 20, 1),
        new RectInt(1245, 953, 21, 2),
        new RectInt(883, 952, 11, 4),
        new RectInt(951, 953, 15, 3),
        new RectInt(997, 952, 9, 4),
        new RectInt(1140, 955, 147, 1),
        new RectInt(818, 956, 469, 19),
        new RectInt(818, 975, 64, 1),
        new RectInt(885, 975, 7, 1),
        new RectInt(939, 975, 348, 1),
        new RectInt(987, 976, 99, 1),
        new RectInt(1089, 976, 155, 1),
        new RectInt(895, 975, 8, 4),
        new RectInt(939, 976, 10, 3),
        new RectInt(952, 976, 9, 3),
        new RectInt(987, 977, 7, 3),
        new RectInt(1022, 977, 10, 3),
        new RectInt(1074, 977, 12, 3),
        new RectInt(1089, 977, 9, 3),
        new RectInt(1143, 977, 11, 3),
        new RectInt(1183, 977, 16, 3),
        new RectInt(1261, 976, 26, 44),
        new RectInt(1157, 980, 65, 42),
        new RectInt(1197, 1022, 25, 1),
        new RectInt(1198, 1023, 25, 1),
        new RectInt(818, 976, 19, 50),
        new RectInt(818, 1026, 22, 10),
        new RectInt(1199, 1024, 24, 12),
        new RectInt(818, 1036, 19, 37),
        new RectInt(1199, 1036, 21, 41),
        new RectInt(1199, 1077, 24, 9),
        new RectInt(818, 1073, 22, 14),
        new RectInt(818, 1087, 19, 46),
        new RectInt(818, 1133, 18, 3),
        new RectInt(818, 1136, 19, 1),
        new RectInt(818, 1137, 21, 8),
        new RectInt(1199, 1086, 21, 72),
        new RectInt(1223, 1141, 1, 17),
        new RectInt(1199, 1158, 25, 9),
        new RectInt(818, 1145, 18, 43),
        new RectInt(839, 1186, 9, 2),
        new RectInt(818, 1188, 30, 1),
        new RectInt(818, 1189, 64, 8),
        new RectInt(1199, 1167, 21, 44),
        new RectInt(818, 1197, 67, 16),
        new RectInt(818, 1213, 64, 8),
        new RectInt(1199, 1211, 25, 10),
        new RectInt(818, 1221, 19, 3),
        new RectInt(1199, 1221, 21, 3),
        new RectInt(1157, 1224, 18, 1),
        new RectInt(818, 1224, 42, 11),
        new RectInt(864, 1224, 18, 11),
        new RectInt(818, 1235, 64, 2),
        new RectInt(818, 1237, 65, 20),
        new RectInt(818, 1257, 64, 7),
        new RectInt(1156, 1225, 19, 39),
        new RectInt(1155, 1264, 20, 1),
        new RectInt(1199, 1224, 22, 41),
        new RectInt(1287, 1257, 1, 8),
        new RectInt(1153, 1265, 22, 1),
        new RectInt(818, 1264, 42, 3),
        new RectInt(1009, 1264, 20, 3),
        new RectInt(1060, 1263, 8, 4),
        new RectInt(1112, 1264, 19, 3),
        new RectInt(1152, 1266, 23, 1),
        new RectInt(818, 1267, 357, 1),
        new RectInt(1199, 1265, 21, 3),
        new RectInt(818, 1268, 402, 1),
        new RectInt(1246, 1265, 11, 4),
        new RectInt(1280, 1265, 8, 4),
        new RectInt(818, 1269, 470, 18),
        new RectInt(1004, 1287, 14, 1),
        new RectInt(1179, 1287, 109, 1),
        new RectInt(818, 1287, 20, 3),
        new RectInt(1004, 1288, 13, 2),
        new RectInt(1058, 1287, 11, 3),
        new RectInt(1163, 1287, 13, 4),
        new RectInt(1179, 1288, 21, 32),
        new RectInt(1199, 1320, 1, 35),
        new RectInt(1182, 1355, 18, 1),
        new RectInt(1174, 1157, 26, 44), // 8F EastCore 电梯右半等待区
    };

    static readonly RectInt[] RestroomWalls8 =
    {
        new RectInt(925, 952, 25, 3),
        new RectInt(966, 952, 29, 3),
        new RectInt(1223, 952, 21, 2),
        new RectInt(1266, 952, 20, 2),
        new RectInt(1029, 1263, 30, 3),
        new RectInt(954, 1264, 54, 2),
        new RectInt(925, 889, 3, 66),
        new RectInt(994, 889, 2, 66),
        new RectInt(1057, 1222, 2, 44),
    };

    static readonly RectInt[] RoomWalls8 =
    {
        new RectInt(894, 952, 30, 3),
        new RectInt(1006, 952, 133, 3),
        new RectInt(903, 975, 35, 3),
        new RectInt(837, 976, 57, 1),
        new RectInt(961, 976, 25, 2),
        new RectInt(1244, 976, 15, 3),
        new RectInt(994, 977, 27, 2),
        new RectInt(1032, 977, 41, 2),
        new RectInt(1098, 977, 44, 2),
        new RectInt(1154, 977, 28, 2),
        new RectInt(1199, 977, 22, 2),
        new RectInt(1244, 1020, 42, 2),
        new RectInt(837, 1023, 91, 1),
        new RectInt(849, 1107, 68, 2),
        new RectInt(1230, 1107, 56, 2),
        new RectInt(836, 1133, 92, 2),
        new RectInt(1220, 1135, 59, 2),
        new RectInt(848, 1186, 33, 2),
        new RectInt(1092, 1218, 57, 2),
        new RectInt(837, 1221, 44, 2),
        new RectInt(1220, 1221, 66, 2),
        new RectInt(1068, 1263, 16, 3),
        new RectInt(860, 1264, 18, 2),
        new RectInt(1175, 1265, 23, 2),
        new RectInt(1220, 1265, 25, 3),
        new RectInt(1257, 1265, 22, 3),
        new RectInt(838, 1287, 165, 2),
        new RectInt(1018, 1287, 39, 2),
        new RectInt(1069, 1287, 93, 3),
        new RectInt(1203, 1288, 84, 2),
        new RectInt(836, 1145, 2, 42),
        new RectInt(837, 976, 2, 49),
        new RectInt(837, 1036, 2, 36),
        new RectInt(837, 1087, 2, 49),
        new RectInt(860, 1221, 3, 13),
        new RectInt(882, 975, 2, 49),
        new RectInt(892, 975, 2, 49),
        new RectInt(931, 1192, 3, 23),
        new RectInt(949, 976, 2, 45),
        new RectInt(985, 976, 1, 45),
        new RectInt(1017, 1288, 2, 67),
        new RectInt(1019, 977, 2, 44),
        new RectInt(1069, 1288, 3, 67),
        new RectInt(1086, 976, 2, 45),
        new RectInt(1154, 977, 2, 44),
        new RectInt(1175, 1224, 2, 43),
        new RectInt(1195, 1224, 3, 43),
        new RectInt(1220, 1036, 2, 40),
        new RectInt(1220, 1086, 2, 71),
        new RectInt(1220, 1167, 3, 43),
        new RectInt(1221, 1221, 2, 47),
        new RectInt(1256, 1107, 2, 30),
        new RectInt(1257, 1221, 2, 46),
        new RectInt(1258, 976, 2, 46),
    };

    static readonly RectInt[] OuterWalls8 =
    {
        new RectInt(815, 882, 475, 1),
        new RectInt(812, 883, 480, 1),
        new RectInt(811, 884, 482, 1),
        new RectInt(811, 885, 483, 3),
        new RectInt(811, 888, 470, 1),
        new RectInt(1282, 888, 12, 1),
        new RectInt(811, 889, 8, 1),
        new RectInt(879, 889, 5, 1),
        new RectInt(929, 1022, 268, 1),
        new RectInt(929, 1023, 269, 1),
        new RectInt(929, 1024, 270, 4),
        new RectInt(1042, 1028, 157, 1),
        new RectInt(929, 1028, 7, 2),
        new RectInt(929, 1030, 6, 2),
        new RectInt(1192, 1029, 7, 58),
        new RectInt(1154, 1087, 45, 1),
        new RectInt(1152, 1088, 47, 5),
        new RectInt(1152, 1093, 41, 1),
        new RectInt(1152, 1094, 7, 2),
        new RectInt(1152, 1096, 6, 59),
        new RectInt(1152, 1155, 7, 1),
        new RectInt(1287, 889, 7, 287),
        new RectInt(929, 1032, 7, 153),
        new RectInt(904, 1185, 32, 1),
        new RectInt(882, 1186, 54, 4),
        new RectInt(882, 1190, 53, 2),
        new RectInt(882, 1192, 7, 1),
        new RectInt(882, 1193, 6, 4),
        new RectInt(1198, 1193, 1, 9),
        new RectInt(882, 1213, 6, 2),
        new RectInt(882, 1215, 7, 1),
        new RectInt(976, 1215, 111, 1),
        new RectInt(882, 1216, 208, 1),
        new RectInt(1192, 1202, 7, 15),
        new RectInt(882, 1217, 209, 1),
        new RectInt(1191, 1217, 8, 1),
        new RectInt(1288, 1176, 6, 44),
        new RectInt(882, 1218, 210, 4),
        new RectInt(882, 1222, 72, 1),
        new RectInt(882, 1223, 5, 1),
        new RectInt(1150, 1218, 49, 6),
        new RectInt(1150, 1224, 7, 1),
        new RectInt(1287, 1220, 7, 5),
        new RectInt(1085, 1222, 7, 5),
        new RectInt(1150, 1225, 6, 10),
        new RectInt(1288, 1225, 6, 15),
        new RectInt(1287, 1240, 7, 14),
        new RectInt(1085, 1227, 6, 32),
        new RectInt(1085, 1259, 7, 1),
        new RectInt(1149, 1235, 7, 25),
        new RectInt(1131, 1260, 25, 4),
        new RectInt(1131, 1264, 24, 1),
        new RectInt(1131, 1265, 22, 1),
        new RectInt(1085, 1260, 27, 7),
        new RectInt(1131, 1266, 21, 1),
        new RectInt(811, 890, 7, 382),
        new RectInt(1288, 1254, 6, 55),
        new RectInt(812, 1272, 6, 83),
        new RectInt(812, 1355, 188, 1),
        new RectInt(1288, 1309, 7, 47),
        new RectInt(812, 1356, 483, 4),
        new RectInt(813, 1360, 481, 1),
        new RectInt(815, 1361, 478, 1),
        new RectInt(1136, 1362, 156, 1),
    };

    // 5F 南塔的走廊、天井与外墙：全部按 conv 6 实测，比 6F 整体北移约 2 px。
    static readonly RectInt[] Corridors5 =
    {
        new RectInt(891, 511, 44, 6),
        new RectInt(884, 517, 51, 13),
        new RectInt(891, 530, 44, 6),
        new RectInt(891, 1188, 45, 1),
        new RectInt(890, 1189, 46, 5),
        new RectInt(884, 1194, 52, 14),
        new RectInt(890, 1208, 46, 6),
        new RectInt(1095, 1217, 59, 2),
        new RectInt(1096, 1219, 58, 39),
        new RectInt(1096, 1258, 57, 1),
        new RectInt(1117, 1259, 18, 1),
        new RectInt(1117, 1260, 17, 5),
    };

    static readonly RectInt[] IndoorCorridors5 =
    {
        new RectInt(853, 272, 22, 1),
        new RectInt(957, 271, 14, 2),
        new RectInt(1144, 271, 14, 2),
        new RectInt(852, 273, 23, 1),
        new RectInt(910, 272, 17, 2),
        new RectInt(957, 273, 15, 1),
        new RectInt(1006, 271, 15, 3),
        new RectInt(1024, 271, 17, 3),
        new RectInt(1074, 271, 16, 3),
        new RectInt(1092, 271, 16, 3),
        new RectInt(1144, 273, 15, 1),
        new RectInt(1193, 273, 19, 1),
        new RectInt(1248, 272, 23, 2),
        new RectInt(821, 274, 470, 2),
        new RectInt(821, 276, 471, 18),
        new RectInt(821, 294, 66, 1),
        new RectInt(944, 294, 11, 1),
        new RectInt(956, 294, 10, 1),
        new RectInt(989, 294, 13, 1),
        new RectInt(1024, 294, 12, 1),
        new RectInt(1146, 294, 12, 1),
        new RectInt(1161, 294, 131, 1),
        new RectInt(1161, 295, 88, 1),
        new RectInt(1267, 295, 25, 1),
        new RectInt(889, 294, 9, 3),
        new RectInt(944, 295, 10, 2),
        new RectInt(957, 295, 9, 2),
        new RectInt(990, 295, 12, 2),
        new RectInt(1025, 295, 11, 2),
        new RectInt(1079, 294, 11, 3),
        new RectInt(1092, 294, 13, 3),
        new RectInt(1147, 295, 11, 2),
        new RectInt(821, 295, 65, 12),
        new RectInt(1161, 296, 65, 13),
        new RectInt(1267, 296, 24, 21),
        new RectInt(1161, 309, 66, 23),
        new RectInt(1266, 317, 25, 20),
        new RectInt(1161, 332, 64, 7),
        new RectInt(1266, 337, 26, 2),
        new RectInt(1161, 339, 63, 1),
        new RectInt(1248, 297, 16, 43),
        new RectInt(1266, 339, 25, 1),
        new RectInt(821, 307, 66, 34),
        new RectInt(1161, 340, 7, 1),
        new RectInt(1184, 340, 40, 1),
        new RectInt(1202, 341, 22, 1),
        new RectInt(821, 341, 19, 3),
        new RectInt(1203, 342, 24, 11),
        new RectInt(821, 344, 22, 10),
        new RectInt(1203, 353, 22, 1),
        new RectInt(821, 354, 20, 74),
        new RectInt(1203, 354, 21, 76),
        new RectInt(821, 428, 22, 12),
        new RectInt(1203, 430, 24, 11),
        new RectInt(821, 440, 20, 2),
        new RectInt(1203, 441, 22, 2),
        new RectInt(821, 442, 22, 10),
        new RectInt(1203, 443, 24, 11),
        new RectInt(1203, 454, 21, 21),
        new RectInt(1197, 475, 2, 3),
        new RectInt(1202, 475, 22, 3),
        new RectInt(821, 452, 20, 41),
        new RectInt(1203, 478, 21, 19),
        new RectInt(821, 493, 22, 13),
        new RectInt(938, 509, 2, 1),
        new RectInt(1204, 497, 20, 32),
        new RectInt(821, 506, 20, 24),
        new RectInt(1204, 529, 23, 4),
        new RectInt(937, 510, 3, 26),
        new RectInt(1205, 533, 22, 5),
        new RectInt(821, 530, 22, 10),
        new RectInt(1204, 538, 23, 2),
        new RectInt(1205, 540, 21, 1),
        new RectInt(821, 540, 20, 2),
        new RectInt(821, 542, 42, 1),
        new RectInt(866, 542, 21, 9),
        new RectInt(821, 543, 43, 10),
        new RectInt(821, 553, 66, 1),
        new RectInt(1205, 541, 19, 21),
        new RectInt(1205, 562, 21, 6),
        new RectInt(1204, 568, 22, 6),
        new RectInt(821, 554, 67, 22),
        new RectInt(1205, 574, 21, 2),
        new RectInt(1204, 576, 22, 1),
        new RectInt(1184, 540, 18, 44),
        new RectInt(1065, 541, 23, 44),
        new RectInt(1161, 585, 21, 1),
        new RectInt(1184, 584, 17, 2),
        new RectInt(821, 576, 66, 11),
        new RectInt(1012, 586, 26, 1),
        new RectInt(1065, 585, 24, 2),
        new RectInt(1160, 586, 22, 1),
        new RectInt(821, 587, 67, 1),
        new RectInt(1011, 587, 27, 1),
        new RectInt(1064, 587, 25, 1),
        new RectInt(1159, 587, 23, 1),
        new RectInt(1204, 577, 20, 11),
        new RectInt(821, 588, 470, 20),
        new RectInt(877, 608, 213, 1),
        new RectInt(1092, 608, 199, 1),
        new RectInt(897, 609, 13, 1),
        new RectInt(1182, 609, 22, 1),
        new RectInt(822, 608, 19, 3),
        new RectInt(897, 610, 12, 1),
        new RectInt(911, 609, 14, 2),
        new RectInt(987, 609, 13, 2),
        new RectInt(1002, 609, 13, 2),
        new RectInt(1077, 609, 13, 2),
        new RectInt(1092, 609, 15, 2),
        new RectInt(1164, 609, 14, 2),
        new RectInt(1182, 610, 21, 30),
        new RectInt(1001, 949, 12, 1),
        new RectInt(853, 950, 25, 1),
        new RectInt(888, 949, 12, 2),
        new RectInt(955, 950, 21, 1),
        new RectInt(1000, 950, 13, 1),
        new RectInt(1079, 949, 11, 2),
        new RectInt(1092, 949, 12, 2),
        new RectInt(1147, 949, 11, 2),
        new RectInt(821, 951, 451, 1),
        new RectInt(821, 952, 472, 21),
        new RectInt(821, 973, 21, 1),
        new RectInt(887, 973, 13, 1),
        new RectInt(991, 973, 11, 1),
        new RectInt(1091, 973, 14, 1),
        new RectInt(1226, 973, 23, 1),
        new RectInt(1265, 973, 28, 1),
        new RectInt(1024, 973, 13, 2),
        new RectInt(1079, 973, 11, 2),
        new RectInt(1092, 974, 13, 1),
        new RectInt(1184, 973, 17, 2),
        new RectInt(888, 974, 11, 2),
        new RectInt(945, 973, 9, 3),
        new RectInt(956, 973, 11, 3),
        new RectInt(992, 974, 9, 2),
        new RectInt(1161, 975, 43, 1),
        new RectInt(1205, 975, 19, 1),
        new RectInt(1248, 975, 14, 1),
        new RectInt(1161, 976, 64, 1),
        new RectInt(1161, 977, 66, 7),
        new RectInt(1161, 984, 64, 26),
        new RectInt(1161, 1010, 66, 8),
        new RectInt(1248, 976, 15, 42),
        new RectInt(1266, 974, 27, 44),
        new RectInt(821, 974, 20, 45),
        new RectInt(1201, 1018, 26, 1),
        new RectInt(821, 1019, 21, 1),
        new RectInt(1202, 1019, 25, 1),
        new RectInt(1203, 1020, 23, 4),
        new RectInt(1204, 1024, 22, 8),
        new RectInt(821, 1020, 23, 14),
        new RectInt(1203, 1032, 21, 39),
        new RectInt(1203, 1071, 23, 13),
        new RectInt(1203, 1084, 21, 2),
        new RectInt(1203, 1086, 23, 12),
        new RectInt(821, 1034, 20, 71),
        new RectInt(821, 1105, 23, 12),
        new RectInt(821, 1117, 20, 2),
        new RectInt(821, 1119, 22, 13),
        new RectInt(1203, 1098, 21, 34),
        new RectInt(1202, 1132, 22, 6),
        new RectInt(1202, 1138, 24, 14),
        new RectInt(1202, 1152, 23, 2),
        new RectInt(1203, 1154, 23, 2),
        new RectInt(1204, 1156, 22, 9),
        new RectInt(821, 1132, 20, 40),
        new RectInt(1204, 1165, 20, 8),
        new RectInt(821, 1172, 22, 11),
        new RectInt(821, 1183, 20, 2),
        new RectInt(1204, 1173, 19, 31),
        new RectInt(1204, 1204, 20, 2),
        new RectInt(936, 1199, 1, 15),
        new RectInt(821, 1185, 63, 32),
        new RectInt(821, 1217, 31, 1),
        new RectInt(866, 1217, 5, 1),
        new RectInt(872, 1217, 5, 1),
        new RectInt(1204, 1206, 22, 12),
        new RectInt(1204, 1218, 21, 1),
        new RectInt(821, 1218, 20, 2),
        new RectInt(821, 1220, 22, 1),
        new RectInt(845, 1220, 18, 1),
        new RectInt(866, 1220, 20, 1),
        new RectInt(821, 1221, 42, 12),
        new RectInt(865, 1221, 21, 12),
        new RectInt(821, 1233, 65, 21),
        new RectInt(865, 1254, 21, 9),
        new RectInt(1183, 1220, 18, 43),
        new RectInt(1160, 1263, 20, 1),
        new RectInt(1013, 1264, 20, 1),
        new RectInt(1064, 1263, 12, 2),
        new RectInt(1159, 1264, 22, 1),
        new RectInt(1204, 1219, 20, 46),
        new RectInt(1251, 1263, 10, 2),
        new RectInt(821, 1254, 42, 12),
        new RectInt(936, 1265, 157, 1),
        new RectInt(1117, 1265, 17, 1),
        new RectInt(1157, 1265, 68, 1),
        new RectInt(1251, 1265, 11, 1),
        new RectInt(1284, 1263, 8, 3),
        new RectInt(821, 1266, 471, 6),
        new RectInt(820, 1272, 472, 2),
        new RectInt(820, 1274, 471, 11),
        new RectInt(1007, 1285, 31, 1),
        new RectInt(1077, 1285, 30, 1),
        new RectInt(1092, 1286, 14, 1),
        new RectInt(1277, 1285, 14, 2),
        new RectInt(820, 1285, 14, 3),
        new RectInt(1008, 1286, 13, 2),
        new RectInt(1023, 1286, 15, 2),
        new RectInt(1077, 1286, 13, 2),
        new RectInt(1179, 1153, 27, 44), // 5F 南塔 EastCore 电梯右半等待区
        new RectInt(1178, 476, 28, 42),  // 5F 北塔 EastCore 电梯右半等待区
    };

    static readonly RectInt Courtyard5 = new RectInt(940, 1025, 1196 - 940, 1213 - 1025);
    static readonly RectInt Courtyard5North = new RectInt(940, 347, 1196 - 940, 533 - 347);

    static readonly RectInt[] Corridors6 = new RectInt[]
    {
        new RectInt(892, 1190, 43, 1), new RectInt(892, 1191, 45, 5), new RectInt(888, 1196, 49, 2), new RectInt(887, 1198, 50, 1),
        new RectInt(886, 1199, 51, 8), new RectInt(887, 1207, 50, 2), new RectInt(888, 1209, 49, 2), new RectInt(888, 1211, 48, 1),
        new RectInt(892, 1212, 44, 4), new RectInt(893, 1216, 4, 1), new RectInt(1096, 1220, 57, 13), new RectInt(1095, 1233, 58, 24),
        new RectInt(1096, 1257, 57, 3), new RectInt(1097, 1260, 56, 1), new RectInt(1099, 1261, 54, 1), new RectInt(1116, 1262, 17, 1),
        new RectInt(1116, 1263, 16, 1), new RectInt(1117, 1264, 15, 1), new RectInt(1118, 1265, 14, 2), new RectInt(1119, 1267, 13, 1),
    };

    static readonly RectInt[] IndoorCorridors6 = new RectInt[]
    {
        new RectInt(886, 887, 1, 1), new RectInt(889, 887, 1, 1), new RectInt(1227, 887, 1, 1), new RectInt(1231, 886, 25, 2),
        new RectInt(1290, 887, 1, 1), new RectInt(1001, 951, 10, 2), new RectInt(889, 951, 12, 3), new RectInt(954, 952, 16, 2),
        new RectInt(999, 953, 12, 1), new RectInt(1143, 951, 16, 3), new RectInt(1250, 952, 21, 2), new RectInt(822, 954, 469, 20),
        new RectInt(889, 974, 402, 1), new RectInt(889, 975, 9, 1), new RectInt(956, 975, 10, 1), new RectInt(991, 975, 10, 1),
        new RectInt(1078, 975, 26, 1), new RectInt(1148, 975, 11, 1), new RectInt(1184, 975, 18, 1), new RectInt(1264, 975, 27, 1),
        new RectInt(889, 976, 8, 1), new RectInt(944, 975, 10, 2), new RectInt(957, 976, 9, 1), new RectInt(991, 976, 10, 1),
        new RectInt(1023, 975, 13, 2), new RectInt(1079, 976, 10, 1), new RectInt(1092, 976, 11, 1), new RectInt(1148, 976, 10, 1),
        new RectInt(1184, 976, 17, 2), new RectInt(1247, 978, 16, 1), new RectInt(822, 974, 64, 44), new RectInt(892, 1017, 1, 1),
        new RectInt(1247, 979, 17, 39), new RectInt(822, 1018, 20, 1), new RectInt(900, 1017, 54, 2), new RectInt(956, 1017, 33, 2),
        new RectInt(991, 1017, 30, 2), new RectInt(1024, 1017, 65, 2), new RectInt(1092, 1017, 66, 2), new RectInt(1161, 978, 63, 41),
        new RectInt(1247, 1018, 16, 1), new RectInt(1266, 976, 25, 43), new RectInt(822, 1019, 19, 1), new RectInt(1201, 1019, 23, 1),
        new RectInt(822, 1020, 20, 1), new RectInt(1203, 1020, 23, 1), new RectInt(932, 1021, 1, 1), new RectInt(1203, 1021, 24, 1),
        new RectInt(1204, 1022, 23, 1), new RectInt(1249, 1022, 1, 1), new RectInt(1263, 1022, 1, 1), new RectInt(1265, 1022, 1, 1),
        new RectInt(1268, 1022, 1, 1), new RectInt(1272, 1021, 19, 2), new RectInt(822, 1021, 21, 13), new RectInt(1204, 1023, 22, 11),
        new RectInt(823, 1034, 20, 1), new RectInt(1204, 1034, 20, 2), new RectInt(1204, 1036, 19, 2), new RectInt(823, 1035, 18, 5),
        new RectInt(1204, 1038, 20, 2), new RectInt(822, 1040, 19, 8), new RectInt(823, 1048, 18, 23), new RectInt(1204, 1040, 19, 31),
        new RectInt(1204, 1071, 20, 1), new RectInt(823, 1071, 20, 15), new RectInt(1204, 1072, 22, 15), new RectInt(1204, 1087, 20, 1),
        new RectInt(1204, 1088, 19, 28), new RectInt(933, 1132, 1, 1), new RectInt(1289, 1023, 2, 110), new RectInt(823, 1086, 18, 49),
        new RectInt(933, 1135, 1, 1), new RectInt(823, 1135, 20, 10), new RectInt(1203, 1116, 20, 38), new RectInt(1203, 1154, 21, 1),
        new RectInt(823, 1145, 18, 17), new RectInt(1203, 1155, 23, 15), new RectInt(885, 1183, 1, 1), new RectInt(843, 1183, 8, 2),
        new RectInt(823, 1162, 17, 24), new RectInt(843, 1185, 7, 1), new RectInt(823, 1186, 29, 1), new RectInt(935, 1190, 2, 1),
        new RectInt(823, 1187, 63, 9), new RectInt(823, 1196, 65, 2), new RectInt(823, 1198, 64, 1), new RectInt(1203, 1170, 20, 31),
        new RectInt(823, 1199, 63, 8), new RectInt(1204, 1201, 19, 7), new RectInt(823, 1207, 64, 2), new RectInt(823, 1209, 65, 3),
        new RectInt(1096, 1216, 1, 1), new RectInt(1152, 1216, 1, 1), new RectInt(823, 1212, 63, 8), new RectInt(824, 1220, 62, 1),
        new RectInt(1204, 1208, 22, 13), new RectInt(1289, 1136, 2, 85), new RectInt(1160, 1221, 20, 1), new RectInt(824, 1221, 18, 2),
        new RectInt(1065, 1222, 1, 1), new RectInt(1159, 1222, 21, 1), new RectInt(824, 1223, 40, 12), new RectInt(866, 1223, 21, 12),
        new RectInt(1064, 1235, 2, 16), new RectInt(824, 1235, 63, 21), new RectInt(865, 1256, 22, 1), new RectInt(1095, 1257, 1, 3),
        new RectInt(1095, 1260, 2, 1), new RectInt(1095, 1261, 4, 1), new RectInt(867, 1257, 20, 6), new RectInt(1065, 1262, 24, 2), new RectInt(1072, 1262, 10, 4),
        new RectInt(1226, 1262, 36, 2), new RectInt(1265, 1262, 26, 2), new RectInt(824, 1256, 40, 9), new RectInt(1116, 1264, 1, 1),
        new RectInt(1232, 1264, 16, 1), new RectInt(1251, 1264, 11, 1), new RectInt(1281, 1264, 10, 1), new RectInt(824, 1265, 85, 1),
        new RectInt(1010, 1264, 23, 2), new RectInt(1159, 1262, 21, 4), new RectInt(1204, 1221, 19, 45), new RectInt(824, 1266, 248, 1),
        new RectInt(1116, 1265, 2, 2), new RectInt(1159, 1266, 22, 1), new RectInt(1204, 1266, 21, 1), new RectInt(1252, 1265, 10, 2),
        new RectInt(1283, 1265, 8, 2), new RectInt(824, 1267, 267, 1), new RectInt(1115, 1267, 4, 1), new RectInt(1158, 1267, 133, 1),
        new RectInt(824, 1268, 467, 19), new RectInt(824, 1287, 12, 1), new RectInt(1008, 1287, 14, 1), new RectInt(1076, 1287, 35, 1),
        new RectInt(1112, 1287, 179, 1), new RectInt(1076, 1288, 31, 1), new RectInt(824, 1288, 13, 3), new RectInt(1008, 1288, 13, 3),
        new RectInt(1024, 1287, 14, 4), new RectInt(1077, 1289, 12, 2), new RectInt(1092, 1289, 15, 2), new RectInt(1276, 1288, 15, 3),
        new RectInt(1289, 1291, 2, 64), new RectInt(1021, 1355, 1, 1), new RectInt(1092, 1355, 1, 1), new RectInt(1099, 1355, 192, 2),
        new RectInt(1177, 1155, 27, 51), // 6F EastCore 电梯右半等待区
    };

    static readonly RectInt[] RestroomWalls6 = new RectInt[]
    {
        new RectInt(999, 887, 1, 24), new RectInt(931, 888, 2, 62), new RectInt(998, 912, 2, 38), new RectInt(928, 951, 24, 1),
        new RectInt(971, 951, 1, 1), new RectInt(973, 951, 19, 1), new RectInt(994, 951, 6, 1), new RectInt(970, 952, 30, 1),
        new RectInt(1230, 952, 18, 1), new RectInt(928, 952, 25, 1), new RectInt(970, 953, 28, 1), new RectInt(1230, 953, 19, 1),
        new RectInt(1271, 952, 18, 1), new RectInt(1062, 1223, 2, 11), new RectInt(1062, 1235, 1, 6), new RectInt(1061, 1242, 2, 3),
        new RectInt(1062, 1246, 1, 4), new RectInt(1062, 1251, 2, 6), new RectInt(1063, 1258, 1, 1), new RectInt(959, 1263, 14, 1),
        new RectInt(1062, 1259, 2, 4), new RectInt(959, 1264, 50, 1), new RectInt(1033, 1264, 34, 1),
    };

    static readonly RectInt[] RoomWalls6 = new RectInt[]
    {
        new RectInt(1012, 951, 1, 1), new RectInt(1015, 951, 8, 1), new RectInt(901, 951, 26, 2), new RectInt(1011, 952, 131, 1),
        new RectInt(898, 975, 45, 1), new RectInt(954, 975, 1, 1), new RectInt(966, 975, 24, 1), new RectInt(1001, 975, 21, 1),
        new RectInt(1036, 975, 41, 1), new RectInt(1104, 975, 43, 1), new RectInt(1159, 975, 24, 1), new RectInt(1202, 975, 19, 1),
        new RectInt(1250, 975, 13, 1), new RectInt(897, 976, 46, 1), new RectInt(966, 976, 24, 1), new RectInt(1001, 976, 21, 1),
        new RectInt(1036, 976, 42, 1), new RectInt(1103, 976, 44, 1), new RectInt(1158, 976, 25, 1), new RectInt(1036, 977, 1, 1),
        new RectInt(1038, 977, 39, 1), new RectInt(1104, 977, 43, 1), new RectInt(1159, 977, 24, 1), new RectInt(1201, 976, 20, 1),
        new RectInt(1250, 976, 15, 1), new RectInt(1263, 978, 2, 1), new RectInt(954, 976, 2, 16), new RectInt(989, 977, 2, 16),
        new RectInt(988, 994, 3, 1), new RectInt(988, 995, 2, 1), new RectInt(988, 996, 3, 1), new RectInt(988, 997, 2, 1),
        new RectInt(988, 998, 3, 1), new RectInt(989, 999, 2, 3), new RectInt(989, 1003, 1, 1), new RectInt(1021, 977, 2, 26),
        new RectInt(988, 1004, 2, 1), new RectInt(1019, 1004, 4, 1), new RectInt(1159, 978, 1, 37), new RectInt(886, 974, 2, 43),
        new RectInt(954, 993, 1, 24), new RectInt(989, 1005, 1, 12), new RectInt(1021, 1005, 2, 12), new RectInt(1089, 976, 2, 41),
        new RectInt(1158, 1016, 2, 1), new RectInt(1264, 979, 1, 38), new RectInt(842, 1018, 49, 1), new RectInt(893, 1018, 6, 1),
        new RectInt(1263, 1018, 2, 1), new RectInt(841, 1019, 90, 1), new RectInt(842, 1020, 89, 1), new RectInt(1250, 1019, 39, 1),
        new RectInt(1250, 1021, 12, 1), new RectInt(1264, 1021, 1, 1), new RectInt(1266, 1021, 1, 1), new RectInt(1269, 1021, 2, 1),
        new RectInt(1224, 1034, 1, 1), new RectInt(1224, 1035, 1, 1), new RectInt(1223, 1036, 2, 1), new RectInt(1224, 1038, 1, 1),
        new RectInt(841, 1035, 1, 34), new RectInt(841, 1070, 1, 1), new RectInt(1223, 1040, 2, 30), new RectInt(1224, 1071, 1, 1),
        new RectInt(1224, 1087, 1, 1), new RectInt(852, 1106, 70, 1), new RectInt(879, 1108, 42, 1), new RectInt(841, 1086, 1, 45),
        new RectInt(841, 1132, 4, 1), new RectInt(848, 1132, 15, 1), new RectInt(870, 1132, 9, 1), new RectInt(1223, 1088, 2, 44),
        new RectInt(841, 1133, 91, 1), new RectInt(1223, 1133, 66, 2), new RectInt(1223, 1136, 2, 17), new RectInt(1224, 1154, 1, 1),
        new RectInt(841, 1145, 1, 16), new RectInt(851, 1184, 33, 1), new RectInt(840, 1162, 2, 23), new RectInt(850, 1185, 34, 1),
        new RectInt(852, 1186, 32, 1), new RectInt(1223, 1170, 2, 37), new RectInt(937, 1191, 1, 19), new RectInt(936, 1211, 2, 3),
        new RectInt(1097, 1217, 54, 2), new RectInt(842, 1221, 38, 1), new RectInt(1223, 1221, 66, 1), new RectInt(1261, 1223, 3, 1),
        new RectInt(1262, 1224, 1, 8), new RectInt(1262, 1233, 2, 1), new RectInt(864, 1223, 1, 11), new RectInt(1262, 1234, 1, 3),
        new RectInt(1262, 1238, 2, 1), new RectInt(1262, 1239, 1, 1), new RectInt(864, 1256, 1, 1), new RectInt(864, 1257, 2, 5),
        new RectInt(1180, 1222, 2, 41), new RectInt(1223, 1223, 2, 40), new RectInt(1262, 1241, 2, 22), new RectInt(864, 1263, 16, 1),
        new RectInt(1180, 1264, 3, 1), new RectInt(1201, 1222, 2, 42), new RectInt(1223, 1264, 3, 1), new RectInt(1228, 1264, 1, 1),
        new RectInt(1231, 1264, 1, 1), new RectInt(1248, 1264, 2, 1), new RectInt(1262, 1264, 3, 1), new RectInt(1267, 1264, 2, 1),
        new RectInt(1271, 1264, 9, 1), new RectInt(1068, 1264, 3, 1), new RectInt(1082, 1264, 5, 1), new RectInt(1180, 1265, 23, 1), new RectInt(1223, 1265, 28, 1),
        new RectInt(1082, 1266, 5, 1), new RectInt(1181, 1266, 22, 1), new RectInt(1225, 1266, 26, 1), new RectInt(1262, 1265, 20, 1),
        new RectInt(836, 1287, 171, 1), new RectInt(1022, 1287, 1, 1), new RectInt(1111, 1287, 1, 1), new RectInt(1038, 1287, 37, 1),
        new RectInt(837, 1288, 170, 1), new RectInt(1038, 1289, 38, 1), new RectInt(1107, 1288, 168, 1), new RectInt(1021, 1288, 2, 47),
        new RectInt(1021, 1336, 3, 17), new RectInt(1022, 1354, 2, 1), new RectInt(1089, 1289, 2, 65),
    };

    static readonly RectInt[] ExtraWalls6 = new RectInt[]
    {
        new RectInt(1158, 888, 2, 7), new RectInt(1159, 896, 1, 7), new RectInt(887, 888, 1, 35), new RectInt(1224, 888, 2, 35),
        new RectInt(886, 924, 2, 1), new RectInt(838, 925, 50, 1), new RectInt(1179, 924, 47, 2), new RectInt(838, 927, 41, 1),
        new RectInt(883, 927, 1, 1), new RectInt(886, 927, 2, 1), new RectInt(887, 928, 1, 22), new RectInt(1224, 927, 2, 23),
        new RectInt(877, 951, 11, 1), new RectInt(1159, 904, 2, 47), new RectInt(1163, 951, 1, 1), new RectInt(1167, 951, 16, 1),
        new RectInt(1186, 951, 2, 1), new RectInt(1212, 951, 3, 1), new RectInt(1217, 951, 1, 1), new RectInt(1220, 951, 1, 1),
        new RectInt(1224, 951, 3, 1), new RectInt(823, 951, 29, 2), new RectInt(876, 952, 12, 1), new RectInt(1159, 952, 30, 1),
        new RectInt(1211, 952, 18, 1), new RectInt(1200, 1091, 3, 24), new RectInt(1200, 1116, 2, 37), new RectInt(881, 1221, 3, 1),
        new RectInt(887, 1224, 2, 10), new RectInt(887, 1257, 2, 5), new RectInt(953, 1224, 2, 38), new RectInt(881, 1263, 77, 1),
        new RectInt(909, 1265, 49, 1),
    };

    static readonly RectInt[] OuterWalls6 = new RectInt[]
    {
        new RectInt(818, 880, 111, 1), new RectInt(933, 880, 58, 1), new RectInt(816, 881, 479, 1), new RectInt(816, 882, 480, 1),
        new RectInt(815, 883, 481, 2), new RectInt(815, 886, 75, 1), new RectInt(892, 886, 44, 1), new RectInt(1008, 886, 145, 1),
        new RectInt(1158, 886, 72, 1), new RectInt(1256, 886, 40, 1), new RectInt(815, 887, 6, 43), new RectInt(933, 1019, 267, 1),
        new RectInt(933, 1020, 269, 1), new RectInt(933, 1022, 270, 2), new RectInt(933, 1025, 6, 1), new RectInt(1197, 1025, 6, 1),
        new RectInt(933, 1026, 5, 5), new RectInt(816, 931, 5, 102), new RectInt(816, 1034, 6, 5), new RectInt(816, 1040, 5, 7),
        new RectInt(816, 1048, 6, 21), new RectInt(1198, 1026, 5, 56), new RectInt(1197, 1083, 6, 1), new RectInt(1155, 1084, 48, 1),
        new RectInt(1154, 1085, 49, 1), new RectInt(933, 1032, 6, 55), new RectInt(1153, 1086, 50, 3), new RectInt(1153, 1090, 6, 1),
        new RectInt(934, 1088, 5, 49), new RectInt(1153, 1091, 5, 61), new RectInt(934, 1138, 6, 44), new RectInt(890, 1183, 50, 1),
        new RectInt(886, 1184, 54, 2), new RectInt(886, 1187, 53, 2), new RectInt(886, 1190, 5, 5), new RectInt(1198, 1208, 5, 6),
        new RectInt(886, 1212, 5, 3), new RectInt(1155, 1215, 48, 1), new RectInt(886, 1216, 6, 1), new RectInt(897, 1216, 196, 1),
        new RectInt(1154, 1216, 49, 1), new RectInt(817, 1070, 5, 149), new RectInt(1153, 1217, 50, 3), new RectInt(886, 1217, 209, 4),
        new RectInt(1153, 1221, 6, 1), new RectInt(886, 1222, 69, 1), new RectInt(1089, 1222, 6, 10), new RectInt(1291, 887, 5, 351),
        new RectInt(1290, 1239, 6, 11), new RectInt(1089, 1233, 5, 28), new RectInt(1153, 1222, 5, 39), new RectInt(1133, 1262, 16, 1),
        new RectInt(1151, 1262, 7, 1), new RectInt(1089, 1262, 26, 4), new RectInt(1132, 1263, 26, 3), new RectInt(1091, 1267, 23, 1),
        new RectInt(1132, 1267, 25, 1), new RectInt(817, 1220, 6, 51), new RectInt(818, 1272, 5, 82), new RectInt(818, 1355, 29, 1),
        new RectInt(818, 1356, 280, 1), new RectInt(1291, 1251, 5, 105), new RectInt(818, 1357, 478, 1), new RectInt(819, 1359, 477, 1),
        new RectInt(820, 1360, 476, 1), new RectInt(821, 1361, 474, 1), new RectInt(1000, 1362, 295, 1), new RectInt(1252, 1363, 41, 1),
    };

    static readonly RectInt[] ExtraWalls7 = new RectInt[]
    {
        new RectInt(884, 888, 2, 36), new RectInt(1156, 888, 2, 64), new RectInt(1223, 888, 2, 35), new RectInt(1176, 924, 49, 4),
        new RectInt(838, 925, 48, 3), new RectInt(884, 929, 2, 22), new RectInt(1223, 929, 2, 23), new RectInt(821, 952, 28, 3),
        new RectInt(874, 952, 12, 2), new RectInt(1156, 953, 32, 3), new RectInt(1210, 953, 20, 3), new RectInt(1198, 1088, 2, 65),
        new RectInt(1154, 1154, 22, 1), new RectInt(1198, 1154, 1, 1), new RectInt(886, 1224, 2, 11), new RectInt(952, 1224, 2, 40),
        new RectInt(886, 1256, 2, 8), new RectInt(885, 1265, 73, 1),
    };

    static readonly RectInt[] RestroomWalls7 = new RectInt[]
    {
        new RectInt(930, 887, 1, 64), new RectInt(996, 887, 2, 64), new RectInt(930, 952, 23, 2), new RectInt(970, 952, 28, 2),
        new RectInt(1231, 953, 16, 2), new RectInt(1269, 953, 19, 2), new RectInt(1060, 1224, 2, 40), new RectInt(959, 1265, 50, 2),
        new RectInt(1034, 1265, 28, 1),
    };

    static readonly RectInt[] RoomWalls7 = new RectInt[]
    {
        new RectInt(929, 888, 1, 63), new RectInt(1020, 896, 2, 56), new RectInt(899, 952, 30, 2), new RectInt(1011, 953, 128, 1),
        new RectInt(896, 974, 46, 4), new RectInt(965, 974, 23, 3), new RectInt(999, 974, 23, 2), new RectInt(885, 975, 1, 44),
        new RectInt(954, 975, 1, 43), new RectInt(1032, 975, 44, 2), new RectInt(1103, 975, 42, 2), new RectInt(1156, 975, 25, 2),
        new RectInt(1200, 975, 21, 2), new RectInt(1248, 975, 15, 2), new RectInt(1088, 976, 1, 42), new RectInt(1020, 977, 2, 41),
        new RectInt(986, 978, 2, 40), new RectInt(1156, 978, 2, 40), new RectInt(1261, 978, 2, 41), new RectInt(1125, 1019, 26, 1),
        new RectInt(1155, 1019, 36, 1), new RectInt(841, 1020, 90, 2), new RectInt(1248, 1020, 40, 1), new RectInt(1222, 1032, 2, 39),
        new RectInt(839, 1034, 1, 36), new RectInt(1223, 1083, 1, 50), new RectInt(839, 1085, 2, 47), new RectInt(850, 1106, 72, 1),
        new RectInt(1233, 1106, 54, 4), new RectInt(1258, 1111, 3, 22), new RectInt(839, 1133, 93, 3), new RectInt(1223, 1134, 55, 2),
        new RectInt(1223, 1137, 1, 19), new RectInt(1258, 1137, 3, 1), new RectInt(839, 1147, 2, 37), new RectInt(1223, 1167, 2, 44),
        new RectInt(1288, 1176, 1, 42), new RectInt(851, 1184, 32, 3), new RectInt(898, 1189, 13, 1), new RectInt(935, 1190, 2, 25),
        new RectInt(1160, 1217, 16, 1), new RectInt(840, 1219, 43, 1), new RectInt(1095, 1219, 56, 3), new RectInt(840, 1221, 44, 2),
        new RectInt(1223, 1222, 64, 1), new RectInt(862, 1224, 2, 9), new RectInt(1178, 1224, 2, 40), new RectInt(1200, 1224, 1, 40),
        new RectInt(1223, 1224, 2, 40), new RectInt(1259, 1224, 2, 40), new RectInt(862, 1255, 2, 9), new RectInt(862, 1265, 22, 3),
        new RectInt(1072, 1265, 15, 4), new RectInt(1178, 1265, 23, 3), new RectInt(1223, 1265, 25, 2), new RectInt(1259, 1265, 19, 2),
        new RectInt(1034, 1267, 27, 1), new RectInt(840, 1288, 165, 3), new RectInt(1020, 1288, 39, 2), new RectInt(1072, 1288, 2, 66),
        new RectInt(1089, 1289, 76, 1), new RectInt(1179, 1289, 60, 2), new RectInt(1020, 1291, 2, 63), new RectInt(1179, 1292, 2, 62),
        new RectInt(815, 1314, 1, 13), new RectInt(823, 1355, 16, 1),
    };

    static readonly RectInt[] IndoorCorridors7 = new RectInt[]
    {
        new RectInt(999, 887, 24, 9), new RectInt(999, 896, 21, 57), new RectInt(887, 952, 12, 3), new RectInt(850, 953, 24, 2),
        new RectInt(954, 953, 16, 2), new RectInt(999, 953, 12, 2), new RectInt(1140, 953, 16, 2), new RectInt(1189, 953, 21, 4),
        new RectInt(1248, 953, 21, 3), new RectInt(850, 955, 306, 1), new RectInt(821, 956, 335, 1), new RectInt(1231, 956, 58, 1),
        new RectInt(821, 957, 468, 17), new RectInt(821, 974, 75, 1), new RectInt(943, 974, 22, 1), new RectInt(989, 974, 10, 3),
        new RectInt(1023, 974, 266, 1), new RectInt(821, 975, 64, 45), new RectInt(887, 975, 9, 4), new RectInt(943, 975, 11, 4),
        new RectInt(956, 975, 9, 3), new RectInt(1023, 975, 9, 3), new RectInt(1077, 975, 26, 1), new RectInt(1146, 975, 10, 3),
        new RectInt(1182, 975, 18, 3), new RectInt(1222, 975, 1, 3), new RectInt(1246, 975, 2, 3), new RectInt(1264, 975, 25, 45),
        new RectInt(1077, 976, 11, 2), new RectInt(1090, 976, 13, 2), new RectInt(1159, 978, 64, 41), new RectInt(1246, 978, 15, 42),
        new RectInt(1192, 1019, 31, 1), new RectInt(821, 1020, 20, 14), new RectInt(1200, 1020, 23, 1), new RectInt(1246, 1020, 2, 2),
        new RectInt(1201, 1021, 22, 1), new RectInt(1202, 1022, 23, 2), new RectInt(1203, 1024, 22, 8), new RectInt(1203, 1032, 19, 8),
        new RectInt(821, 1034, 18, 37), new RectInt(1202, 1040, 20, 32), new RectInt(821, 1071, 20, 14), new RectInt(1202, 1072, 23, 11),
        new RectInt(1202, 1083, 21, 5), new RectInt(821, 1085, 18, 52), new RectInt(1201, 1088, 22, 69), new RectInt(821, 1137, 21, 10),
        new RectInt(1225, 1139, 1, 18), new RectInt(821, 1147, 18, 38), new RectInt(1201, 1157, 25, 10), new RectInt(1201, 1167, 22, 28),
        new RectInt(842, 1183, 43, 1), new RectInt(842, 1184, 9, 1), new RectInt(821, 1185, 30, 3), new RectInt(821, 1188, 63, 7),
        new RectInt(821, 1195, 66, 13), new RectInt(1202, 1195, 21, 17), new RectInt(822, 1208, 65, 4), new RectInt(822, 1212, 62, 4),
        new RectInt(1202, 1212, 24, 10), new RectInt(821, 1216, 63, 3), new RectInt(821, 1219, 19, 5), new RectInt(1202, 1222, 21, 46),
        new RectInt(822, 1224, 40, 10), new RectInt(865, 1224, 21, 10), new RectInt(1159, 1224, 19, 42), new RectInt(955, 1226, 1, 38),
        new RectInt(1059, 1226, 1, 38), new RectInt(822, 1234, 64, 2), new RectInt(822, 1236, 67, 19), new RectInt(822, 1255, 40, 14),
        new RectInt(865, 1255, 24, 1), new RectInt(865, 1256, 21, 9), new RectInt(955, 1264, 105, 1), new RectInt(1010, 1265, 24, 3),
        new RectInt(1063, 1265, 9, 2), new RectInt(1249, 1265, 10, 3), new RectInt(1279, 1265, 9, 3), new RectInt(1158, 1266, 20, 2),
        new RectInt(885, 1267, 74, 1), new RectInt(1062, 1267, 10, 2), new RectInt(885, 1268, 149, 1), new RectInt(1088, 1268, 4, 1),
        new RectInt(1115, 1268, 17, 1), new RectInt(1157, 1268, 21, 1), new RectInt(1202, 1268, 86, 1), new RectInt(822, 1269, 250, 1),
        new RectInt(1088, 1269, 200, 1), new RectInt(822, 1270, 466, 18), new RectInt(822, 1288, 18, 4), new RectInt(1006, 1288, 14, 4),
        new RectInt(1060, 1288, 12, 3), new RectInt(1075, 1288, 213, 1), new RectInt(1075, 1289, 14, 2), new RectInt(1166, 1289, 13, 2),
        new RectInt(1240, 1289, 48, 2),
        new RectInt(1175, 1155, 26, 44), // 7F EastCore 电梯右半等待区
    };

    static readonly RectInt[] Corridors7 = new RectInt[]
    {
        new RectInt(891, 1190, 44, 5),
        new RectInt(887, 1195, 48, 17),
        new RectInt(891, 1212, 44, 4),
        new RectInt(1095, 1221, 57, 41),
        new RectInt(1115, 1262, 17, 6),
    };

    static readonly RectInt[] OuterWalls7 = new RectInt[]
    {
        new RectInt(818, 880, 65, 1), new RectInt(888, 880, 405, 1), new RectInt(815, 881, 479, 1), new RectInt(815, 882, 480, 1),
        new RectInt(814, 883, 481, 4), new RectInt(814, 887, 8, 1), new RectInt(883, 887, 5, 1), new RectInt(1288, 887, 7, 1),
        new RectInt(814, 888, 7, 128), new RectInt(1289, 888, 6, 217), new RectInt(815, 1016, 6, 192), new RectInt(936, 1019, 145, 1),
        new RectInt(1082, 1019, 11, 1), new RectInt(1094, 1019, 31, 1), new RectInt(932, 1020, 268, 1), new RectInt(932, 1021, 269, 1),
        new RectInt(932, 1022, 270, 2), new RectInt(932, 1024, 271, 2), new RectInt(932, 1026, 7, 62), new RectInt(1196, 1026, 7, 14),
        new RectInt(1196, 1040, 6, 41), new RectInt(1156, 1081, 46, 1), new RectInt(1155, 1082, 47, 1), new RectInt(1154, 1083, 48, 2),
        new RectInt(1153, 1085, 49, 2), new RectInt(1153, 1087, 7, 66), new RectInt(1176, 1087, 26, 1), new RectInt(933, 1088, 6, 74),
        new RectInt(1288, 1105, 7, 5), new RectInt(1289, 1110, 6, 109), new RectInt(1153, 1153, 8, 1), new RectInt(1200, 1154, 1, 6),
        new RectInt(933, 1162, 7, 22), new RectInt(887, 1183, 42, 1), new RectInt(884, 1184, 55, 3), new RectInt(884, 1187, 54, 2),
        new RectInt(884, 1189, 7, 1), new RectInt(912, 1189, 26, 1), new RectInt(884, 1190, 6, 5), new RectInt(1201, 1195, 1, 5),
        new RectInt(1195, 1200, 7, 1), new RectInt(1196, 1201, 6, 16), new RectInt(815, 1208, 7, 8), new RectInt(884, 1212, 6, 4),
        new RectInt(815, 1216, 6, 8), new RectInt(884, 1216, 7, 1), new RectInt(934, 1216, 5, 1), new RectInt(884, 1217, 204, 1),
        new RectInt(1195, 1217, 7, 1), new RectInt(884, 1218, 210, 1), new RectInt(1153, 1218, 49, 1), new RectInt(884, 1219, 211, 2),
        new RectInt(1152, 1219, 50, 5), new RectInt(1288, 1219, 7, 22), new RectInt(885, 1221, 210, 1), new RectInt(886, 1222, 209, 1),
        new RectInt(886, 1223, 71, 1), new RectInt(960, 1223, 135, 1), new RectInt(815, 1224, 7, 90), new RectInt(1087, 1224, 8, 1),
        new RectInt(1152, 1224, 7, 39), new RectInt(1088, 1225, 7, 32), new RectInt(1287, 1241, 8, 13), new RectInt(1288, 1254, 7, 101),
        new RectInt(1088, 1257, 6, 1), new RectInt(1088, 1258, 7, 4), new RectInt(1088, 1262, 26, 1), new RectInt(1088, 1263, 27, 5),
        new RectInt(1132, 1263, 27, 3), new RectInt(1132, 1266, 26, 2), new RectInt(1092, 1268, 23, 1), new RectInt(1132, 1268, 25, 1),
        new RectInt(816, 1314, 6, 41), new RectInt(816, 1355, 7, 1), new RectInt(840, 1355, 455, 1), new RectInt(816, 1356, 479, 2),
        new RectInt(816, 1358, 478, 1), new RectInt(816, 1359, 477, 1), new RectInt(817, 1360, 475, 1), new RectInt(818, 1361, 331, 1),
    };

    static readonly RectInt[] OuterWalls5 =
    {
        new RectInt(817, 200, 479, 1),
        new RectInt(815, 201, 482, 1),
        new RectInt(814, 202, 484, 4),
        new RectInt(814, 206, 76, 1),
        new RectInt(952, 206, 5, 1),
        new RectInt(961, 206, 59, 1),
        new RectInt(1031, 206, 62, 1),
        new RectInt(1158, 206, 71, 1),
        new RectInt(1291, 206, 7, 1),
        new RectInt(814, 207, 7, 4),
        new RectInt(814, 211, 6, 8),
        new RectInt(1292, 207, 6, 64),
        new RectInt(1291, 271, 7, 5),
        new RectInt(1292, 276, 6, 20),
        new RectInt(1291, 296, 7, 41),
        new RectInt(1292, 337, 6, 2),
        new RectInt(936, 340, 50, 1),
        new RectInt(987, 340, 33, 1),
        new RectInt(1021, 340, 67, 1),
        new RectInt(1096, 340, 59, 1),
        new RectInt(1156, 340, 5, 1),
        new RectInt(1168, 340, 16, 1),
        new RectInt(934, 341, 268, 1),
        new RectInt(934, 342, 269, 5),
        new RectInt(814, 219, 7, 133),
        new RectInt(815, 352, 6, 8),
        new RectInt(814, 360, 7, 8),
        new RectInt(1197, 347, 6, 55),
        new RectInt(1155, 402, 48, 1),
        new RectInt(1154, 403, 49, 5),
        new RectInt(933, 347, 7, 85),
        new RectInt(1154, 408, 6, 32),
        new RectInt(1154, 440, 5, 5),
        new RectInt(1153, 445, 6, 29),
        new RectInt(1153, 474, 25, 1),
        new RectInt(933, 432, 6, 73),
        new RectInt(887, 505, 52, 1),
        new RectInt(884, 506, 55, 3),
        new RectInt(884, 509, 54, 1),
        new RectInt(884, 510, 53, 1),
        new RectInt(1153, 475, 1, 40),
        new RectInt(884, 511, 7, 6),
        new RectInt(1198, 519, 6, 14),
        new RectInt(1198, 533, 7, 1),
        new RectInt(1112, 534, 93, 1),
        new RectInt(884, 530, 7, 6),
        new RectInt(989, 535, 216, 1),
        new RectInt(884, 536, 321, 2),
        new RectInt(884, 538, 320, 1),
        new RectInt(884, 539, 317, 1),
        new RectInt(884, 540, 268, 1),
        new RectInt(884, 541, 73, 1),
        new RectInt(815, 368, 6, 240),
        new RectInt(1291, 339, 7, 335),
        new RectInt(1256, 674, 42, 1),
        new RectInt(1116, 675, 182, 1),
        new RectInt(815, 608, 7, 69),
        new RectInt(920, 676, 377, 1),
        new RectInt(815, 677, 482, 1),
        new RectInt(815, 678, 481, 1),
        new RectInt(815, 679, 479, 1),
        new RectInt(816, 680, 407, 1),
        new RectInt(816, 681, 264, 1),
        new RectInt(817, 682, 119, 1),
        new RectInt(818, 879, 479, 1),
        new RectInt(816, 880, 483, 2),
        new RectInt(815, 882, 484, 2),
        new RectInt(815, 884, 74, 1),
        new RectInt(929, 884, 5, 1),
        new RectInt(978, 884, 321, 1),
        new RectInt(815, 885, 7, 43),
        new RectInt(935, 1017, 145, 1),
        new RectInt(933, 1018, 268, 1),
        new RectInt(933, 1019, 269, 1),
        new RectInt(933, 1020, 270, 3),
        new RectInt(1116, 1023, 87, 1),
        new RectInt(1197, 1024, 7, 8),
        new RectInt(1293, 885, 6, 155),
        new RectInt(933, 1023, 7, 20),
        new RectInt(1292, 1040, 7, 32),
        new RectInt(1197, 1032, 6, 50),
        new RectInt(1158, 1082, 45, 1),
        new RectInt(1156, 1083, 47, 5),
        new RectInt(934, 1043, 6, 77),
        new RectInt(1156, 1088, 6, 40),
        new RectInt(1155, 1128, 7, 23),
        new RectInt(815, 928, 6, 224),
        new RectInt(1155, 1151, 23, 1),
        new RectInt(934, 1120, 7, 62),
        new RectInt(887, 1182, 54, 1),
        new RectInt(884, 1183, 57, 1),
        new RectInt(884, 1184, 56, 3),
        new RectInt(884, 1187, 55, 1),
        new RectInt(884, 1188, 7, 1),
        new RectInt(884, 1189, 6, 5),
        new RectInt(1155, 1152, 1, 43),
        new RectInt(1198, 1198, 6, 15),
        new RectInt(884, 1208, 6, 6),
        new RectInt(1197, 1213, 7, 1),
        new RectInt(884, 1214, 208, 1),
        new RectInt(1157, 1214, 47, 1),
        new RectInt(884, 1215, 211, 4),
        new RectInt(884, 1219, 212, 1),
        new RectInt(1154, 1215, 50, 5),
        new RectInt(886, 1220, 9, 1),
        new RectInt(1089, 1220, 7, 21),
        new RectInt(1292, 1072, 6, 169),
        new RectInt(1088, 1241, 8, 5),
        new RectInt(1291, 1241, 7, 9),
        new RectInt(1154, 1220, 6, 38),
        new RectInt(1089, 1246, 7, 13),
        new RectInt(1135, 1259, 17, 1),
        new RectInt(1153, 1258, 7, 2),
        new RectInt(1089, 1259, 28, 2),
        new RectInt(1134, 1260, 26, 4),
        new RectInt(1090, 1261, 27, 4),
        new RectInt(1134, 1264, 25, 1),
        new RectInt(1093, 1265, 24, 1),
        new RectInt(1134, 1265, 23, 1),
        new RectInt(814, 1152, 7, 120),
        new RectInt(1292, 1250, 6, 24),
        new RectInt(1291, 1274, 7, 32),
        new RectInt(1291, 1306, 6, 47),
        new RectInt(1168, 1353, 129, 1),
        new RectInt(1032, 1354, 16, 1),
        new RectInt(1049, 1354, 248, 1),
        new RectInt(814, 1272, 6, 84),
        new RectInt(891, 1355, 406, 1),
        new RectInt(814, 1356, 483, 1),
        new RectInt(814, 1357, 482, 1),
        new RectInt(814, 1358, 480, 1),
        new RectInt(814, 1359, 344, 1),
        new RectInt(815, 1360, 230, 1),
        new RectInt(816, 1361, 112, 1),
    };

    static readonly RectInt[] ExtraWalls5 =
    {
        new RectInt(1159, 208, 2, 32),
        new RectInt(886, 208, 2, 37),
        new RectInt(841, 246, 47, 1),
        new RectInt(1225, 208, 1, 38),
        new RectInt(840, 247, 48, 1),
        new RectInt(1180, 247, 46, 1),
        new RectInt(885, 249, 3, 1),
        new RectInt(1181, 249, 42, 1),
        new RectInt(1159, 241, 1, 22),
        new RectInt(886, 250, 2, 20),
        new RectInt(1158, 264, 2, 6),
        new RectInt(1225, 249, 1, 21),
        new RectInt(822, 271, 30, 1),
        new RectInt(1158, 271, 34, 1),
        new RectInt(822, 273, 29, 1),
        new RectInt(875, 271, 14, 2),
        new RectInt(1159, 273, 33, 1),
        new RectInt(1212, 271, 14, 2),
        new RectInt(1200, 409, 2, 62),
        new RectInt(1199, 472, 3, 1),
        new RectInt(1200, 474, 2, 1),
        new RectInt(1200, 475, 1, 1),
        new RectInt(1183, 476, 9, 1),
        new RectInt(1199, 476, 2, 1),
        new RectInt(1158, 541, 2, 1),
        new RectInt(1158, 543, 1, 1),
        new RectInt(887, 543, 1, 7),
        new RectInt(1088, 542, 3, 8),
        new RectInt(1088, 551, 2, 1),
        new RectInt(884, 551, 4, 1),
        new RectInt(1090, 552, 1, 1),
        new RectInt(887, 553, 1, 1),
        new RectInt(1088, 575, 2, 8),
        new RectInt(887, 576, 1, 8),
        new RectInt(954, 543, 1, 41),
        new RectInt(1089, 584, 1, 1),
        new RectInt(1158, 544, 2, 40),
        new RectInt(887, 585, 32, 1),
        new RectInt(953, 585, 2, 1),
        new RectInt(1089, 585, 3, 1),
        new RectInt(1094, 585, 1, 1),
        new RectInt(1157, 585, 3, 1),
        new RectInt(887, 586, 69, 1),
        new RectInt(1089, 586, 70, 1),
        new RectInt(888, 587, 68, 1),
        new RectInt(1089, 587, 69, 1),
        new RectInt(1180, 636, 1, 7),
        new RectInt(1179, 644, 2, 29),
        new RectInt(1203, 636, 1, 37),
        new RectInt(1224, 886, 1, 1),
        new RectInt(1223, 887, 2, 1),
        new RectInt(1224, 888, 1, 1),
        new RectInt(886, 886, 1, 35),
        new RectInt(1223, 889, 2, 32),
        new RectInt(842, 922, 1, 1),
        new RectInt(844, 922, 38, 1),
        new RectInt(885, 922, 2, 1),
        new RectInt(840, 923, 47, 1),
        new RectInt(1179, 922, 46, 2),
        new RectInt(1223, 925, 2, 19),
        new RectInt(1224, 945, 1, 1),
        new RectInt(886, 925, 1, 22),
        new RectInt(1158, 886, 1, 62),
        new RectInt(1223, 947, 2, 1),
        new RectInt(1214, 949, 12, 1),
        new RectInt(822, 948, 30, 2),
        new RectInt(878, 948, 9, 2),
        new RectInt(1158, 949, 33, 1),
        new RectInt(1213, 950, 13, 1),
        new RectInt(1200, 1089, 2, 38),
        new RectInt(1199, 1128, 3, 3),
        new RectInt(1199, 1132, 2, 19),
        new RectInt(1192, 1152, 9, 1),
        new RectInt(887, 1222, 1, 10),
        new RectInt(888, 1233, 1, 1),
        new RectInt(887, 1255, 1, 6),
        new RectInt(954, 1221, 1, 40),
        new RectInt(886, 1262, 2, 1),
        new RectInt(953, 1262, 2, 1),
        new RectInt(882, 1263, 74, 1),
        new RectInt(882, 1265, 53, 1),
    };

    static readonly RectInt[] RestroomWalls5 =
    {
        new RectInt(954, 208, 2, 55),
        new RectInt(955, 264, 1, 4),
        new RectInt(954, 269, 2, 1),
        new RectInt(1227, 208, 1, 62),
        new RectInt(928, 271, 28, 1),
        new RectInt(890, 271, 19, 2),
        new RectInt(927, 272, 29, 1),
        new RectInt(1227, 271, 20, 2),
        new RectInt(1271, 271, 18, 2),
        new RectInt(1226, 540, 1, 1),
        new RectInt(1228, 540, 1, 1),
        new RectInt(1224, 541, 65, 1),
        new RectInt(1224, 543, 2, 17),
        new RectInt(1224, 561, 1, 1),
        new RectInt(1062, 542, 2, 43),
        new RectInt(1224, 577, 2, 8),
        new RectInt(957, 586, 54, 1),
        new RectInt(1038, 586, 26, 1),
        new RectInt(957, 587, 53, 1),
        new RectInt(1038, 587, 25, 1),
        new RectInt(1224, 586, 65, 1),
        new RectInt(930, 886, 2, 7),
        new RectInt(931, 894, 1, 9),
        new RectInt(930, 904, 2, 18),
        new RectInt(931, 923, 1, 4),
        new RectInt(930, 928, 2, 20),
        new RectInt(998, 886, 2, 62),
        new RectInt(976, 949, 24, 1),
        new RectInt(1227, 949, 20, 1),
        new RectInt(1273, 949, 18, 1),
        new RectInt(929, 949, 25, 1),
        new RectInt(976, 950, 23, 1),
        new RectInt(1227, 950, 22, 1),
        new RectInt(1271, 950, 20, 1),
        new RectInt(1272, 951, 19, 1),
        new RectInt(1062, 1221, 1, 12),
        new RectInt(1062, 1234, 2, 1),
        new RectInt(1062, 1236, 1, 2),
        new RectInt(1062, 1239, 2, 1),
        new RectInt(1062, 1241, 1, 3),
        new RectInt(1062, 1245, 2, 1),
        new RectInt(1062, 1247, 1, 14),
        new RectInt(1061, 1262, 2, 1),
        new RectInt(1034, 1263, 29, 1),
        new RectInt(957, 1263, 55, 1),
        new RectInt(1033, 1264, 30, 1),
    };

    static readonly RectInt[] RoomWalls5 =
    {
        new RectInt(1022, 207, 2, 16),
        new RectInt(1090, 208, 2, 36),
        new RectInt(971, 271, 34, 1),
        new RectInt(972, 273, 33, 1),
        new RectInt(1021, 224, 2, 49),
        new RectInt(1041, 271, 32, 2),
        new RectInt(1090, 245, 1, 28),
        new RectInt(1108, 271, 35, 2),
        new RectInt(887, 294, 1, 1),
        new RectInt(955, 294, 1, 1),
        new RectInt(966, 294, 22, 1),
        new RectInt(1002, 294, 21, 1),
        new RectInt(1105, 294, 40, 1),
        new RectInt(898, 294, 45, 1),
        new RectInt(966, 295, 23, 1),
        new RectInt(1105, 295, 41, 1),
        new RectInt(899, 296, 42, 1),
        new RectInt(967, 296, 22, 1),
        new RectInt(1002, 295, 22, 1),
        new RectInt(1036, 294, 42, 2),
        new RectInt(1105, 296, 40, 1),
        new RectInt(1249, 295, 17, 1),
        new RectInt(886, 295, 2, 11),
        new RectInt(954, 295, 2, 18),
        new RectInt(987, 297, 2, 18),
        new RectInt(986, 316, 3, 1),
        new RectInt(1264, 297, 2, 19),
        new RectInt(954, 314, 3, 5),
        new RectInt(1022, 297, 2, 23),
        new RectInt(954, 320, 2, 1),
        new RectInt(1021, 321, 3, 1),
        new RectInt(954, 322, 3, 2),
        new RectInt(954, 325, 2, 13),
        new RectInt(987, 317, 2, 21),
        new RectInt(1022, 323, 2, 15),
        new RectInt(1158, 294, 2, 44),
        new RectInt(1225, 332, 1, 6),
        new RectInt(1090, 294, 1, 45),
        new RectInt(1264, 317, 1, 22),
        new RectInt(887, 307, 1, 33),
        new RectInt(1224, 339, 1, 2),
        new RectInt(1249, 340, 40, 1),
        new RectInt(840, 341, 92, 2),
        new RectInt(1225, 353, 1, 1),
        new RectInt(841, 354, 1, 73),
        new RectInt(1224, 354, 2, 75),
        new RectInt(846, 439, 85, 1),
        new RectInt(841, 440, 90, 1),
        new RectInt(841, 441, 64, 1),
        new RectInt(1225, 441, 64, 1),
        new RectInt(841, 452, 1, 1),
        new RectInt(841, 453, 1, 38),
        new RectInt(841, 492, 1, 1),
        new RectInt(841, 506, 41, 1),
        new RectInt(868, 508, 14, 1),
        new RectInt(1224, 454, 2, 74),
        new RectInt(841, 508, 1, 21),
        new RectInt(935, 512, 1, 22),
        new RectInt(841, 540, 41, 1),
        new RectInt(863, 542, 2, 1),
        new RectInt(864, 543, 1, 7),
        new RectInt(864, 551, 19, 1),
        new RectInt(1202, 540, 2, 27),
        new RectInt(1202, 568, 1, 5),
        new RectInt(1202, 574, 2, 1),
        new RectInt(1202, 576, 1, 7),
        new RectInt(1182, 541, 1, 44),
        new RectInt(1201, 584, 2, 1),
        new RectInt(1182, 586, 21, 1),
        new RectInt(841, 608, 35, 1),
        new RectInt(910, 609, 1, 1),
        new RectInt(1107, 609, 56, 1),
        new RectInt(1204, 609, 85, 1),
        new RectInt(841, 609, 55, 1),
        new RectInt(909, 610, 1, 1),
        new RectInt(925, 609, 61, 1),
        new RectInt(1000, 609, 1, 1),
        new RectInt(1015, 609, 61, 1),
        new RectInt(1108, 610, 55, 1),
        new RectInt(1178, 609, 3, 1),
        new RectInt(1179, 611, 2, 1),
        new RectInt(1203, 610, 86, 1),
        new RectInt(909, 611, 2, 4),
        new RectInt(909, 616, 1, 11),
        new RectInt(909, 628, 2, 6),
        new RectInt(1180, 612, 1, 23),
        new RectInt(1203, 612, 1, 23),
        new RectInt(909, 635, 1, 4),
        new RectInt(909, 640, 2, 1),
        new RectInt(909, 642, 1, 21),
        new RectInt(908, 664, 2, 10),
        new RectInt(999, 611, 2, 63),
        new RectInt(1090, 608, 1, 66),
        new RectInt(908, 675, 3, 1),
        new RectInt(1014, 949, 63, 1),
        new RectInt(900, 949, 28, 1),
        new RectInt(1013, 950, 65, 1),
        new RectInt(1090, 886, 1, 64),
        new RectInt(1104, 949, 42, 1),
        new RectInt(842, 973, 44, 1),
        new RectInt(900, 973, 44, 1),
        new RectInt(967, 973, 23, 1),
        new RectInt(1002, 973, 21, 1),
        new RectInt(1090, 973, 1, 1),
        new RectInt(1249, 973, 15, 1),
        new RectInt(1037, 973, 41, 1),
        new RectInt(1105, 973, 78, 1),
        new RectInt(1201, 973, 24, 1),
        new RectInt(1249, 974, 16, 1),
        new RectInt(841, 974, 46, 1),
        new RectInt(899, 974, 45, 1),
        new RectInt(967, 974, 24, 1),
        new RectInt(1001, 974, 22, 1),
        new RectInt(1037, 975, 1, 1),
        new RectInt(1039, 975, 1, 1),
        new RectInt(1157, 975, 3, 1),
        new RectInt(1204, 975, 1, 1),
        new RectInt(1224, 975, 1, 1),
        new RectInt(1262, 975, 3, 1),
        new RectInt(1225, 976, 1, 1),
        new RectInt(990, 976, 1, 14),
        new RectInt(1021, 976, 2, 14),
        new RectInt(1020, 991, 3, 4),
        new RectInt(990, 991, 2, 6),
        new RectInt(990, 998, 1, 1),
        new RectInt(1021, 996, 2, 4),
        new RectInt(990, 1000, 2, 1),
        new RectInt(1020, 1001, 3, 1),
        new RectInt(1225, 984, 1, 25),
        new RectInt(885, 976, 2, 39),
        new RectInt(954, 973, 1, 42),
        new RectInt(990, 1002, 1, 13),
        new RectInt(1021, 1003, 2, 12),
        new RectInt(841, 976, 2, 40),
        new RectInt(886, 1016, 1, 1),
        new RectInt(1090, 974, 1, 42),
        new RectInt(1158, 976, 2, 40),
        new RectInt(842, 1017, 1, 1),
        new RectInt(885, 1017, 3, 1),
        new RectInt(1263, 976, 2, 41),
        new RectInt(841, 1018, 90, 1),
        new RectInt(842, 1019, 89, 1),
        new RectInt(1249, 1018, 42, 1),
        new RectInt(1224, 1032, 1, 38),
        new RectInt(1224, 1084, 66, 1),
        new RectInt(841, 1034, 2, 69),
        new RectInt(841, 1104, 1, 1),
        new RectInt(856, 1116, 76, 1),
        new RectInt(841, 1117, 91, 1),
        new RectInt(841, 1118, 86, 1),
        new RectInt(929, 1118, 3, 1),
        new RectInt(1224, 1098, 1, 39),
        new RectInt(1226, 1151, 1, 1),
        new RectInt(1228, 1151, 60, 1),
        new RectInt(1290, 1151, 1, 1),
        new RectInt(1225, 1152, 65, 1),
        new RectInt(841, 1132, 1, 39),
        new RectInt(1224, 1165, 1, 7),
        new RectInt(841, 1183, 41, 1),
        new RectInt(936, 1189, 2, 9),
        new RectInt(1223, 1173, 2, 27),
        new RectInt(1224, 1201, 1, 1),
        new RectInt(1223, 1202, 2, 1),
        new RectInt(1224, 1204, 1, 1),
        new RectInt(1224, 1205, 1, 1),
        new RectInt(937, 1199, 1, 13),
        new RectInt(1096, 1215, 56, 1),
        new RectInt(852, 1217, 13, 1),
        new RectInt(871, 1217, 1, 1),
        new RectInt(877, 1217, 2, 1),
        new RectInt(881, 1217, 1, 1),
        new RectInt(1225, 1218, 65, 1),
        new RectInt(841, 1218, 41, 1),
        new RectInt(1224, 1219, 66, 1),
        new RectInt(843, 1220, 1, 1),
        new RectInt(863, 1220, 2, 1),
        new RectInt(1224, 1220, 35, 1),
        new RectInt(1261, 1220, 29, 1),
        new RectInt(1225, 1221, 1, 1),
        new RectInt(863, 1221, 1, 11),
        new RectInt(1224, 1222, 2, 11),
        new RectInt(1225, 1234, 1, 1),
        new RectInt(1261, 1221, 2, 15),
        new RectInt(1224, 1235, 2, 5),
        new RectInt(1225, 1241, 1, 1),
        new RectInt(1261, 1237, 3, 6),
        new RectInt(1224, 1242, 2, 3),
        new RectInt(1225, 1246, 1, 1),
        new RectInt(1261, 1244, 2, 2),
        new RectInt(1261, 1247, 3, 1),
        new RectInt(1224, 1247, 2, 2),
        new RectInt(1225, 1250, 1, 1),
        new RectInt(1224, 1251, 2, 1),
        new RectInt(1225, 1253, 1, 1),
        new RectInt(863, 1254, 1, 8),
        new RectInt(1181, 1221, 1, 41),
        new RectInt(1201, 1221, 2, 41),
        new RectInt(1224, 1254, 2, 8),
        new RectInt(1261, 1249, 2, 13),
        new RectInt(1180, 1263, 23, 1),
        new RectInt(1076, 1263, 12, 1),
        new RectInt(1181, 1264, 22, 1),
        new RectInt(1224, 1263, 26, 1),
        new RectInt(1261, 1263, 22, 1),
        new RectInt(863, 1263, 18, 2),
        new RectInt(1225, 1265, 25, 1),
        new RectInt(1262, 1265, 21, 1),
        new RectInt(834, 1285, 172, 1),
        new RectInt(1107, 1285, 169, 1),
        new RectInt(834, 1286, 173, 1),
        new RectInt(1038, 1285, 38, 1),
        new RectInt(1106, 1286, 170, 1),
        new RectInt(834, 1287, 172, 1),
        new RectInt(1038, 1287, 1, 1),
        new RectInt(1040, 1287, 15, 1),
        new RectInt(1275, 1287, 1, 1),
        new RectInt(1090, 1286, 1, 66),
        new RectInt(1021, 1286, 1, 67),
    };



    // 4F 的走廊：北塔两条东西向白廊 + 两侧竖廊，南塔两条东西向白廊 + 一条东竖廊，
    // 外加贯通南北的连接廊（x822-934 / y688-876）。4F 的主走廊在图纸上是纯白，
    // 这里统一铺米色只影响观感，不影响寻路。
    static readonly RectInt[] BeigeWalls4 =
    {
        new RectInt(935, 519, 3, 22),
        new RectInt(818, 686, 3, 192),
        new RectInt(935, 689, 3, 186),
        new RectInt(935, 1186, 2, 25),
        new RectInt(1095, 1214, 56, 2),
    };

    static readonly RectInt[] StairWalls4 =
    {
        new RectInt(887, 219, 3, 36),
        new RectInt(1155, 219, 4, 62),
        new RectInt(1220, 219, 3, 37),
        new RectInt(843, 256, 48, 4),
        new RectInt(1177, 257, 47, 4),
        new RectInt(887, 261, 3, 19),
        new RectInt(1220, 261, 3, 19),
        new RectInt(825, 281, 39, 3),
        new RectInt(877, 281, 38, 4),
        new RectInt(1211, 281, 36, 3),
        new RectInt(1155, 282, 36, 3),
        new RectInt(1195, 421, 4, 62),
        new RectInt(1181, 484, 18, 1),
        new RectInt(842, 548, 44, 2),
        new RectInt(886, 550, 2, 9),
        new RectInt(953, 551, 3, 38),
        new RectInt(1153, 551, 4, 39),
        new RectInt(1087, 579, 3, 15),
        new RectInt(886, 581, 2, 9),
        new RectInt(887, 589, 127, 4),
        new RectInt(1088, 590, 70, 4),
        new RectInt(1177, 614, 3, 64),
        new RectInt(1178, 614, 59, 3),
        new RectInt(1154, 884, 3, 68),
        new RectInt(1218, 884, 4, 37),
        new RectInt(884, 885, 4, 37),
        new RectInt(1175, 922, 48, 4),
        new RectInt(840, 923, 48, 4),
        new RectInt(1219, 927, 3, 21),
        new RectInt(885, 928, 2, 19),
        new RectInt(825, 948, 29, 3),
        new RectInt(876, 948, 12, 3),
        new RectInt(1155, 949, 32, 3),
        new RectInt(1209, 949, 36, 3),
        new RectInt(1193, 1085, 4, 65),
        new RectInt(863, 1214, 22, 3),
        new RectInt(863, 1217, 2, 11),
        new RectInt(952, 1219, 3, 38),
        new RectInt(863, 1252, 2, 8),
        new RectInt(864, 1257, 144, 4),
    };

    static readonly RectInt[] RestroomWalls4 =
    {
        new RectInt(954, 218, 3, 63),
        new RectInt(928, 282, 29, 3),
        new RectInt(1268, 282, 19, 2),
        new RectInt(1219, 547, 68, 3),
        new RectInt(1059, 550, 3, 40),
        new RectInt(1218, 551, 3, 21),
        new RectInt(1218, 580, 3, 13),
        new RectInt(1033, 591, 30, 2),
        new RectInt(1219, 591, 68, 3),
        new RectInt(994, 883, 3, 65),
        new RectInt(929, 884, 4, 67),
        new RectInt(931, 949, 24, 2),
        new RectInt(972, 949, 26, 2),
        new RectInt(1264, 949, 22, 3),
        new RectInt(1059, 1218, 3, 39),
        new RectInt(1034, 1258, 28, 3),
    };

    static readonly RectInt[] RoomWalls4 =
    {
        new RectInt(1022, 218, 3, 67),
        new RectInt(1086, 218, 3, 67),
        new RectInt(971, 282, 39, 3),
        new RectInt(1040, 282, 35, 3),
        new RectInt(1102, 283, 42, 2),
        new RectInt(1156, 303, 3, 45),
        new RectInt(841, 305, 5, 130),
        new RectInt(844, 305, 48, 3),
        new RectInt(900, 305, 46, 3),
        new RectInt(953, 305, 3, 43),
        new RectInt(968, 305, 24, 3),
        new RectInt(1002, 305, 24, 3),
        new RectInt(1035, 305, 43, 3),
        new RectInt(1087, 305, 3, 43),
        new RectInt(1102, 305, 43, 3),
        new RectInt(1248, 305, 14, 3),
        new RectInt(888, 309, 2, 40),
        new RectInt(987, 309, 3, 39),
        new RectInt(1021, 309, 4, 39),
        new RectInt(1258, 309, 3, 38),
        new RectInt(1248, 348, 39, 3),
        new RectInt(843, 349, 91, 3),
        new RectInt(1218, 364, 4, 73),
        new RectInt(843, 447, 90, 3),
        new RectInt(1220, 448, 67, 3),
        new RectInt(841, 461, 3, 42),
        new RectInt(1218, 464, 3, 70),
        new RectInt(842, 511, 44, 3),
        new RectInt(841, 512, 3, 25),
        new RectInt(1177, 550, 2, 44),
        new RectInt(1197, 550, 3, 40),
        new RectInt(1178, 591, 22, 4),
        new RectInt(859, 612, 39, 4),
        new RectInt(840, 613, 3, 74),
        new RectInt(909, 613, 3, 66),
        new RectInt(926, 613, 61, 3),
        new RectInt(998, 613, 3, 66),
        new RectInt(1015, 613, 58, 3),
        new RectInt(1087, 613, 3, 66),
        new RectInt(1106, 613, 60, 3),
        new RectInt(1086, 883, 2, 69),
        new RectInt(1012, 949, 63, 3),
        new RectInt(1103, 949, 38, 3),
        new RectInt(952, 971, 3, 45),
        new RectInt(898, 972, 44, 3),
        new RectInt(964, 972, 24, 3),
        new RectInt(1000, 972, 22, 4),
        new RectInt(1035, 972, 41, 3),
        new RectInt(1086, 972, 3, 44),
        new RectInt(1103, 972, 42, 3),
        new RectInt(1155, 972, 23, 3),
        new RectInt(886, 973, 3, 43),
        new RectInt(1154, 973, 3, 43),
        new RectInt(1246, 973, 16, 2),
        new RectInt(985, 976, 2, 40),
        new RectInt(1258, 976, 3, 39),
        new RectInt(1018, 977, 3, 39),
        new RectInt(1246, 1016, 40, 3),
        new RectInt(842, 1017, 92, 4),
        new RectInt(841, 1031, 3, 70),
        new RectInt(1218, 1031, 3, 39),
        new RectInt(1220, 1082, 66, 2),
        new RectInt(1218, 1097, 2, 39),
        new RectInt(842, 1113, 90, 3),
        new RectInt(842, 1128, 2, 39),
        new RectInt(1220, 1149, 66, 2),
        new RectInt(1218, 1163, 3, 40),
        new RectInt(843, 1178, 42, 3),
        new RectInt(1218, 1215, 3, 45),
        new RectInt(1220, 1215, 66, 3),
        new RectInt(1175, 1219, 3, 43),
        new RectInt(1195, 1219, 3, 39),
        new RectInt(1254, 1219, 3, 42),
        new RectInt(1073, 1258, 14, 3),
        new RectInt(1176, 1259, 23, 4),
        new RectInt(1219, 1259, 25, 3),
        new RectInt(1255, 1259, 23, 3),
        new RectInt(1114, 1260, 13, 1),
        new RectInt(839, 1281, 167, 2),
        new RectInt(1019, 1281, 3, 65),
        new RectInt(1039, 1281, 35, 3),
        new RectInt(1087, 1281, 2, 65),
        new RectInt(1105, 1281, 166, 3),
    };

    static readonly RectInt[] Corridors4 =
    {
        new RectInt(893, 518, 44, 1),
        new RectInt(893, 519, 42, 2),
        new RectInt(885, 521, 50, 3),
        new RectInt(889, 524, 46, 3),
        new RectInt(890, 527, 45, 2),
        new RectInt(889, 529, 46, 2),
        new RectInt(890, 531, 45, 4),
        new RectInt(892, 535, 43, 1),
        new RectInt(888, 536, 47, 3),
        new RectInt(892, 539, 43, 3),
        new RectInt(892, 542, 46, 1),
        new RectInt(819, 685, 23, 1),
        new RectInt(822, 686, 20, 2),
        new RectInt(822, 688, 116, 1),
        new RectInt(822, 689, 113, 187),
        new RectInt(822, 876, 116, 1),
        new RectInt(822, 877, 98, 1),
        new RectInt(904, 878, 16, 2),
        new RectInt(891, 1185, 47, 1),
        new RectInt(891, 1186, 44, 7),
        new RectInt(885, 1193, 50, 3),
        new RectInt(889, 1196, 46, 5),
        new RectInt(890, 1201, 45, 1),
        new RectInt(886, 1202, 49, 3),
        new RectInt(891, 1205, 44, 6),
        new RectInt(1094, 1217, 55, 1),
        new RectInt(1093, 1218, 56, 37),
        new RectInt(1113, 1255, 36, 1),
        new RectInt(1113, 1256, 17, 2),
    };

    static readonly RectInt[] Courtyards4 =
    {
        new RectInt(940, 357, 1195 - 940, 543 - 357),
        new RectInt(939, 1024, 1192 - 939, 1211 - 1024),
    };

    static readonly RectInt[] IndoorCorridors4 =
    {
        new RectInt(865, 284, 12, 1),
        new RectInt(1192, 284, 19, 1),
        new RectInt(1011, 282, 11, 4),
        new RectInt(958, 282, 13, 4),
        new RectInt(1076, 282, 10, 4),
        new RectInt(1026, 282, 14, 4),
        new RectInt(1145, 283, 10, 3),
        new RectInt(1090, 283, 12, 3),
        new RectInt(824, 285, 53, 1),
        new RectInt(916, 285, 12, 1),
        new RectInt(1192, 285, 95, 1),
        new RectInt(824, 286, 463, 17),
        new RectInt(824, 303, 332, 1),
        new RectInt(1160, 303, 127, 1),
        new RectInt(824, 304, 167, 1),
        new RectInt(1021, 304, 135, 1),
        new RectInt(1160, 304, 84, 2),
        new RectInt(1160, 306, 64, 1),
        new RectInt(1027, 305, 8, 4),
        new RectInt(957, 305, 11, 4),
        new RectInt(1091, 305, 11, 4),
        new RectInt(1146, 305, 10, 4),
        new RectInt(1079, 305, 8, 4),
        new RectInt(1160, 307, 60, 2),
        new RectInt(1160, 309, 59, 39),
        new RectInt(1160, 348, 60, 1),
        new RectInt(1156, 349, 64, 1),
        new RectInt(1201, 350, 20, 1),
        new RectInt(1201, 351, 17, 6),
        new RectInt(1200, 357, 18, 63),
        new RectInt(1196, 420, 22, 1),
        new RectInt(824, 305, 17, 131),
        new RectInt(824, 436, 23, 11),
        new RectInt(1200, 421, 18, 27),
        new RectInt(824, 447, 19, 4),
        new RectInt(1200, 448, 20, 4),
        new RectInt(824, 451, 21, 10),
        new RectInt(1200, 452, 18, 34),
        new RectInt(1195, 486, 23, 1),
        new RectInt(1200, 487, 18, 5),
        new RectInt(824, 461, 17, 43),
        new RectInt(824, 504, 21, 7),
        new RectInt(824, 511, 18, 1),
        new RectInt(1201, 492, 17, 36),
        new RectInt(1195, 528, 23, 3),
        new RectInt(824, 512, 17, 26),
        new RectInt(1201, 531, 17, 12),
        new RectInt(1202, 543, 16, 4),
        new RectInt(824, 538, 21, 10),
        new RectInt(1202, 547, 17, 3),
        new RectInt(824, 548, 18, 3),
        new RectInt(1201, 550, 18, 1),
        new RectInt(1154, 550, 21, 1),
        new RectInt(824, 551, 62, 9),
        new RectInt(1201, 551, 17, 22),
        new RectInt(1201, 573, 18, 7),
        new RectInt(824, 560, 64, 21),
        new RectInt(1158, 551, 17, 39),
        new RectInt(1063, 550, 24, 41),
        new RectInt(824, 581, 62, 10),
        new RectInt(1159, 590, 16, 1),
        new RectInt(1201, 580, 17, 14),
        new RectInt(1064, 591, 23, 3),
        new RectInt(824, 591, 63, 3),
        new RectInt(1015, 593, 18, 1),
        new RectInt(1159, 591, 18, 4),
        new RectInt(1201, 594, 18, 1),
        new RectInt(824, 594, 263, 1),
        new RectInt(1201, 595, 86, 1),
        new RectInt(824, 595, 354, 1),
        new RectInt(824, 596, 463, 16),
        new RectInt(824, 612, 35, 1),
        new RectInt(899, 612, 388, 1),
        new RectInt(1091, 613, 15, 1),
        new RectInt(1002, 613, 13, 1),
        new RectInt(1074, 613, 13, 1),
        new RectInt(1167, 613, 120, 1),
        new RectInt(844, 613, 15, 4),
        new RectInt(899, 613, 10, 4),
        new RectInt(913, 613, 13, 4),
        new RectInt(988, 613, 10, 4),
        new RectInt(1238, 614, 49, 4),
        new RectInt(824, 613, 16, 72),
        new RectInt(904, 880, 16, 3),
        new RectInt(904, 883, 17, 1),
        new RectInt(885, 884, 44, 1),
        new RectInt(889, 885, 40, 43),
        new RectInt(888, 928, 41, 20),
        new RectInt(889, 948, 40, 4),
        new RectInt(855, 949, 21, 3),
        new RectInt(956, 951, 16, 1),
        new RectInt(1188, 951, 21, 2),
        new RectInt(824, 952, 174, 2),
        new RectInt(1154, 953, 132, 1),
        new RectInt(824, 954, 462, 17),
        new RectInt(1086, 971, 200, 1),
        new RectInt(824, 971, 128, 1),
        new RectInt(956, 971, 66, 1),
        new RectInt(1259, 972, 27, 1),
        new RectInt(824, 972, 74, 1),
        new RectInt(1179, 972, 64, 2),
        new RectInt(943, 972, 9, 4),
        new RectInt(956, 972, 8, 4),
        new RectInt(1263, 973, 23, 3),
        new RectInt(890, 973, 8, 3),
        new RectInt(1179, 974, 39, 2),
        new RectInt(1262, 976, 24, 40),
        new RectInt(824, 973, 62, 44),
        new RectInt(1158, 976, 60, 41),
        new RectInt(1199, 1017, 19, 1),
        new RectInt(1199, 1018, 20, 1),
        new RectInt(1199, 1019, 19, 5),
        new RectInt(824, 1017, 18, 14),
        new RectInt(1198, 1024, 20, 54),
        new RectInt(1199, 1078, 19, 4),
        new RectInt(1199, 1082, 21, 2),
        new RectInt(1194, 1084, 26, 1),
        new RectInt(824, 1031, 17, 71),
        new RectInt(824, 1102, 18, 15),
        new RectInt(1198, 1085, 20, 64),
        new RectInt(1198, 1149, 22, 2),
        new RectInt(1192, 1151, 28, 1),
        new RectInt(1193, 1152, 25, 1),
        new RectInt(824, 1117, 17, 62),
        new RectInt(824, 1179, 19, 3),
        new RectInt(1198, 1153, 20, 40),
        new RectInt(824, 1182, 61, 14),
        new RectInt(1192, 1193, 26, 3),
        new RectInt(824, 1196, 65, 5),
        new RectInt(824, 1201, 66, 1),
        new RectInt(824, 1202, 62, 3),
        new RectInt(1199, 1196, 19, 16),
        new RectInt(1094, 1211, 98, 1),
        new RectInt(824, 1205, 61, 9),
        new RectInt(1094, 1212, 57, 2),
        new RectInt(1200, 1212, 18, 6),
        new RectInt(1196, 1218, 22, 1),
        new RectInt(824, 1214, 39, 15),
        new RectInt(824, 1229, 40, 23),
        new RectInt(1199, 1219, 19, 40),
        new RectInt(824, 1252, 39, 9),
        new RectInt(1200, 1259, 18, 2),
        new RectInt(1063, 1259, 10, 3),
        new RectInt(1156, 1259, 19, 3),
        new RectInt(1245, 1259, 9, 3),
        new RectInt(824, 1261, 40, 1),
        new RectInt(1009, 1261, 25, 1),
        new RectInt(1279, 1259, 7, 4),
        new RectInt(1200, 1261, 19, 2),
        new RectInt(824, 1262, 263, 1),
        new RectInt(1093, 1262, 82, 1),
        new RectInt(824, 1263, 352, 1),
        new RectInt(1200, 1263, 86, 1),
        new RectInt(824, 1264, 462, 16),
        new RectInt(1019, 1280, 71, 1),
        new RectInt(1075, 1281, 12, 4),
        new RectInt(1023, 1281, 16, 4),
        new RectInt(1175, 484, 27, 43),  // 4F 北塔 EastCore 电梯右半等待区
        new RectInt(1172, 1151, 28, 41), // 4F 南塔 EastCore 电梯右半等待区
    };

    static readonly RectInt[] OuterWalls4 =
    {
        new RectInt(819, 211, 475, 7),
        new RectInt(816, 215, 8, 470),
        new RectInt(1287, 218, 11, 462),
        new RectInt(934, 350, 267, 7),
        new RectInt(933, 351, 7, 161),
        new RectInt(1193, 356, 7, 58),
        new RectInt(1154, 414, 46, 6),
        new RectInt(1153, 417, 6, 66),
        new RectInt(886, 512, 7, 9),
        new RectInt(887, 512, 53, 6),
        new RectInt(1195, 531, 6, 12),
        new RectInt(886, 539, 6, 12),
        new RectInt(887, 543, 315, 7),
        new RectInt(842, 680, 457, 8),
        new RectInt(920, 877, 376, 6),
        new RectInt(817, 878, 87, 6),
        new RectInt(816, 881, 8, 473),
        new RectInt(1286, 883, 9, 466),
        new RectInt(934, 1017, 265, 7),
        new RectInt(932, 1019, 7, 160),
        new RectInt(1191, 1024, 7, 54),
        new RectInt(1151, 1078, 48, 6),
        new RectInt(1150, 1081, 7, 69),
        new RectInt(885, 1179, 54, 6),
        new RectInt(885, 1185, 6, 8),
        new RectInt(1192, 1196, 7, 17),
        new RectInt(885, 1205, 6, 6),
        new RectInt(885, 1211, 209, 7),
        new RectInt(1151, 1212, 49, 6),
        new RectInt(1149, 1215, 7, 41),
        new RectInt(1087, 1218, 6, 45),
        new RectInt(1088, 1255, 25, 7),
        new RectInt(1130, 1256, 26, 6),
        new RectInt(818, 1347, 476, 8),
    };


    internal struct FloorSpec
    {
        public string Name;
        public float Y;
        public string Scene;
        public string ImageHint;
        public Room[] Rooms;
        public RectInt[] ExtraWalls;
        public RectInt[] Corridors;
        public RectInt[] Courtyards;
        public RectInt[] OuterWalls;
        public float OuterWallHeight;
        public Vector2Int[] Elevators;
        public RectInt[] ElevatorShafts;
        public RectInt[] OutdoorStairs;
        public ExtraStairLanding[] ExtraStairs;
        public RectInt Mask;
        // 逐层验收参数：以前 Run() 里写死的是 6F 的 614/601/602 与外包尺寸，
        // 换一层就会拿错坐标。这里把每层自己的探针点与外轮廓随 Spec 一起给出。
        public Vector2Int ProbeStart;
        public Vector2Int ProbeEnd;
        public Vector2Int ProbeA;
        public Vector2Int ProbeB;
        public float PairMinMeters;
        public float LengthMin;
        public float LengthMax;
        public RectInt Bounds;

        // 有几个体量彼此不通（例如 5F 南北塔只靠 4F 连廊相连），可达性检查就得给每个体量一个起点。
        public Vector2Int[] CheckStarts;

        // 1F 是地面层大厅式布局，房间墙直接照图纸的墙线生成（连门洞一起），
        // 不再按房间矩形四周砌整圈墙，否则一排房间的墙会连成横贯整层的隔断。
        public bool SkipRoomWalls;
        // 图纸墙线表（Assets/Resources 下的 txt，每行 x,y,w,h，已按闭区间减过 1 px）。
        public string WallTable;
        // 房间边界墙带（Tools/adr_room_walls.py 生成）：沿房间矩形四边从图纸上描下来的
        // 真实墙带。墙线表会把 2-3 px 的隔墙、被门洞切碎的短段整条丢掉，这里补上。
        public string RoomWallTable;
    }

    // 6F/7F/8F 只占南塔，掩膜窗口沿用原来那一个。
    static readonly RectInt SouthTowerMask = new RectInt(810, 870, 500, 500);

    // 掩膜窗口是逐层变化的：1F-5F 的体量远大于 6F-8F 的南塔，
    // 固定窗口会让 AddDoors 读到窗口外的下标。所有用到 MaskX0/Y0 的
    // 路径都必须先经过这里。
    static void ApplyMaskWindow(FloorSpec spec)
    {
        MaskX0 = spec.Mask.xMin;
        MaskY0 = spec.Mask.yMin;
        MaskX1 = spec.Mask.xMax;
        MaskY1 = spec.Mask.yMax;
    }

    // 1F 的走廊：塔内大厅是敞开的大空间，这里按墙线之间剩下的空带铺，
    // 另外把南北塔之间的 y760-881 大台阶广场也铺成可走地面（地面层本来就是通的）。
// 1F 首层可行走地面（Ground 广场、中庭及室内走廊，排除墙体、电梯及封闭管井）
    static readonly RectInt[] Corridors1 =
    {
        new RectInt(600, 160, 840, 7),
        new RectInt(600, 167, 116, 1),
        new RectInt(824, 167, 616, 50),
        new RectInt(600, 168, 17, 130),
        new RectInt(730, 173, 57, 1),
        new RectInt(623, 174, 164, 37),
        new RectInt(789, 210, 29, 1),
        new RectInt(623, 211, 81, 21),
        new RectInt(795, 211, 13, 6),
        new RectInt(710, 217, 730, 13),
        new RectInt(710, 230, 309, 1),
        new RectInt(1156, 230, 284, 1),
        new RectInt(710, 231, 113, 1),
        new RectInt(903, 231, 35, 5),
        new RectInt(1156, 231, 226, 1),
        new RectInt(1413, 231, 27, 136),
        new RectInt(623, 232, 80, 1),
        new RectInt(718, 232, 18, 1),
        new RectInt(1156, 232, 121, 6),
        new RectInt(623, 233, 71, 2),
        new RectInt(623, 235, 68, 56),
        new RectInt(903, 236, 116, 1),
        new RectInt(888, 237, 131, 61),
        new RectInt(1156, 238, 126, 8),
        new RectInt(1156, 246, 120, 23),
        new RectInt(1155, 269, 121, 74),
        new RectInt(624, 291, 67, 135),
        new RectInt(600, 298, 18, 134),
        new RectInt(889, 298, 130, 3),
        new RectInt(784, 300, 11, 1),
        new RectInt(1061, 300, 12, 1),
        new RectInt(755, 301, 40, 1),
        new RectInt(813, 301, 271, 1),
        new RectInt(694, 302, 455, 19),
        new RectInt(694, 321, 210, 1),
        new RectInt(1008, 321, 11, 3),
        new RectInt(1021, 321, 128, 1),
        new RectInt(694, 322, 34, 1),
        new RectInt(790, 322, 11, 2),
        new RectInt(878, 322, 11, 2),
        new RectInt(892, 322, 12, 2),
        new RectInt(1021, 322, 64, 1),
        new RectInt(1105, 322, 2, 3),
        new RectInt(1131, 322, 18, 3),
        new RectInt(694, 323, 21, 105),
        new RectInt(718, 323, 10, 2),
        new RectInt(1021, 323, 31, 1),
        new RectInt(790, 324, 12, 1),
        new RectInt(1021, 324, 30, 1),
        new RectInt(1021, 325, 29, 20),
        new RectInt(1105, 325, 16, 35),
        new RectInt(1124, 325, 25, 35),
        new RectInt(1155, 343, 127, 17),
        new RectInt(1027, 345, 17, 2),
        new RectInt(1021, 347, 29, 13),
        new RectInt(1026, 360, 20, 1),
        new RectInt(1048, 360, 2, 6),
        new RectInt(1105, 360, 2, 6),
        new RectInt(1155, 360, 123, 1),
        new RectInt(1027, 361, 19, 5),
        new RectInt(1155, 361, 122, 5),
        new RectInt(943, 366, 345, 1),
        new RectInt(895, 367, 545, 63),
        new RectInt(654, 426, 37, 2),
        new RectInt(654, 428, 35, 18),
        new RectInt(695, 428, 2, 7),
        new RectInt(699, 428, 16, 1),
        new RectInt(699, 429, 13, 5),
        new RectInt(895, 430, 123, 5),
        new RectInt(1149, 430, 291, 6),
        new RectInt(600, 432, 49, 178),
        new RectInt(699, 434, 59, 1),
        new RectInt(695, 435, 323, 40),
        new RectInt(1063, 436, 67, 16),
        new RectInt(1136, 436, 304, 16),
        new RectInt(655, 446, 34, 113),
        new RectInt(1063, 452, 377, 31),
        new RectInt(695, 475, 326, 19),
        new RectInt(1063, 483, 67, 13),
        new RectInt(1136, 483, 304, 10),
        new RectInt(1136, 493, 183, 17),
        new RectInt(1409, 493, 31, 6),
        new RectInt(695, 494, 323, 40),
        new RectInt(1060, 496, 70, 33),
        new RectInt(1424, 499, 16, 6),
        new RectInt(1430, 505, 10, 82),
        new RectInt(1136, 510, 182, 15),
        new RectInt(1156, 525, 162, 103),
        new RectInt(1060, 529, 21, 2),
        new RectInt(1060, 531, 22, 5),
        new RectInt(695, 534, 324, 1),
        new RectInt(695, 535, 325, 1),
        new RectInt(695, 536, 387, 2),
        new RectInt(695, 538, 360, 16),
        new RectInt(1061, 538, 21, 2),
        new RectInt(1061, 540, 20, 39),
        new RectInt(723, 554, 16, 5),
        new RectInt(931, 554, 17, 5),
        new RectInt(655, 559, 60, 195),
        new RectInt(718, 559, 37, 1),
        new RectInt(828, 559, 59, 1),
        new RectInt(889, 559, 38, 42),
        new RectInt(930, 559, 18, 1),
        new RectInt(1022, 559, 18, 1),
        new RectInt(718, 560, 39, 10),
        new RectInt(930, 560, 20, 41),
        new RectInt(1020, 560, 20, 41),
        new RectInt(718, 570, 40, 21),
        new RectInt(1061, 579, 21, 12),
        new RectInt(1431, 587, 9, 29),
        new RectInt(718, 591, 39, 10),
        new RectInt(1061, 591, 20, 12),
        new RectInt(724, 601, 16, 2),
        new RectInt(889, 601, 12, 2),
        new RectInt(934, 601, 13, 2),
        new RectInt(1024, 601, 13, 2),
        new RectInt(718, 603, 363, 1),
        new RectInt(718, 604, 432, 18),
        new RectInt(600, 610, 50, 150),
        new RectInt(1424, 616, 16, 7),
        new RectInt(718, 622, 98, 2),
        new RectInt(875, 622, 26, 2),
        new RectInt(974, 622, 25, 3),
        new RectInt(1071, 622, 79, 1),
        new RectInt(1071, 623, 26, 1),
        new RectInt(1138, 623, 12, 3),
        new RectInt(1408, 623, 32, 5),
        new RectInt(718, 624, 47, 2),
        new RectInt(805, 624, 11, 1),
        new RectInt(875, 624, 11, 1),
        new RectInt(889, 624, 12, 1),
        new RectInt(1071, 624, 12, 1),
        new RectInt(1085, 624, 12, 2),
        new RectInt(985, 625, 3, 2),
        new RectInt(718, 626, 85, 21),
        new RectInt(1156, 628, 163, 1),
        new RectInt(1352, 628, 88, 1),
        new RectInt(1156, 629, 284, 56),
        new RectInt(718, 647, 13, 3),
        new RectInt(786, 647, 17, 3),
        new RectInt(1156, 685, 117, 11),
        new RectInt(1322, 685, 118, 1),
        new RectInt(1417, 686, 23, 14),
        new RectInt(1130, 696, 143, 1),
        new RectInt(882, 697, 391, 1),
        new RectInt(809, 698, 464, 61),
        new RectInt(1416, 700, 24, 92),
        new RectInt(655, 754, 53, 1),
        new RectInt(762, 759, 511, 1),
        new RectInt(600, 760, 673, 33),
        new RectInt(1410, 792, 30, 24),
        new RectInt(600, 793, 679, 23),
        new RectInt(600, 816, 705, 5),
        new RectInt(1399, 816, 41, 5),
        new RectInt(600, 821, 706, 1),
        new RectInt(1322, 821, 118, 1),
        new RectInt(600, 822, 840, 59),
        new RectInt(600, 881, 577, 1),
        new RectInt(1286, 881, 154, 1),
        new RectInt(600, 882, 415, 1),
        new RectInt(1153, 882, 24, 5),
        new RectInt(1286, 882, 123, 10),
        new RectInt(1415, 882, 25, 73),
        new RectInt(600, 883, 94, 1),
        new RectInt(755, 883, 131, 1),
        new RectInt(955, 883, 60, 21),
        new RectInt(600, 884, 49, 5),
        new RectInt(764, 884, 12, 5),
        new RectInt(1153, 887, 29, 1),
        new RectInt(1152, 888, 30, 23),
        new RectInt(600, 889, 50, 13),
        new RectInt(655, 889, 36, 64),
        new RectInt(1287, 892, 122, 42),
        new RectInt(600, 902, 49, 248),
        new RectInt(955, 904, 64, 10),
        new RectInt(1152, 911, 24, 45),
        new RectInt(956, 914, 63, 13),
        new RectInt(978, 927, 19, 6),
        new RectInt(955, 933, 64, 1),
        new RectInt(953, 934, 66, 18),
        new RectInt(1287, 934, 121, 21),
        new RectInt(761, 951, 10, 2),
        new RectInt(824, 951, 14, 2),
        new RectInt(869, 951, 12, 2),
        new RectInt(936, 951, 14, 2),
        new RectInt(953, 952, 67, 1),
        new RectInt(1049, 952, 97, 1),
        new RectInt(655, 953, 59, 83),
        new RectInt(717, 953, 233, 1),
        new RectInt(953, 953, 193, 1),
        new RectInt(717, 954, 429, 2),
        new RectInt(1287, 955, 153, 35),
        new RectInt(717, 956, 459, 11),
        new RectInt(717, 967, 429, 5),
        new RectInt(1152, 967, 24, 24),
        new RectInt(717, 972, 19, 31),
        new RectInt(792, 972, 8, 1),
        new RectInt(804, 972, 12, 1),
        new RectInt(878, 972, 25, 1),
        new RectInt(942, 972, 10, 3),
        new RectInt(955, 972, 11, 3),
        new RectInt(1023, 972, 123, 1),
        new RectInt(792, 973, 7, 2),
        new RectInt(805, 973, 11, 2),
        new RectInt(878, 973, 13, 2),
        new RectInt(894, 973, 9, 2),
        new RectInt(1023, 973, 27, 22),
        new RectInt(1104, 973, 2, 2),
        new RectInt(1124, 973, 22, 40),
        new RectInt(1104, 975, 18, 38),
        new RectInt(1288, 990, 152, 28),
        new RectInt(1152, 991, 30, 22),
        new RectInt(1023, 995, 22, 1),
        new RectInt(1028, 996, 17, 2),
        new RectInt(1023, 998, 27, 7),
        new RectInt(717, 1003, 22, 12),
        new RectInt(1023, 1005, 28, 13),
        new RectInt(1104, 1013, 2, 5),
        new RectInt(1152, 1013, 26, 5),
        new RectInt(717, 1015, 19, 2),
        new RectInt(717, 1017, 22, 13),
        new RectInt(897, 1017, 14, 1),
        new RectInt(897, 1018, 281, 1),
        new RectInt(1286, 1018, 154, 1),
        new RectInt(897, 1019, 543, 62),
        new RectInt(717, 1030, 19, 40),
        new RectInt(654, 1036, 60, 43),
        new RectInt(717, 1070, 22, 9),
        new RectInt(654, 1079, 61, 39),
        new RectInt(720, 1079, 19, 1),
        new RectInt(721, 1080, 16, 5),
        new RectInt(897, 1081, 207, 1),
        new RectInt(1154, 1081, 286, 1),
        new RectInt(897, 1082, 118, 3),
        new RectInt(1155, 1082, 285, 28),
        new RectInt(721, 1085, 294, 22),
        new RectInt(1063, 1088, 21, 7),
        new RectInt(1063, 1095, 18, 39),
        new RectInt(720, 1107, 295, 22),
        new RectInt(1154, 1110, 286, 31),
        new RectInt(654, 1118, 60, 92),
        new RectInt(720, 1129, 298, 17),
        new RectInt(1063, 1134, 21, 11),
        new RectInt(1154, 1141, 254, 1),
        new RectInt(1413, 1141, 27, 6),
        new RectInt(1154, 1142, 124, 65),
        new RectInt(1346, 1142, 61, 1),
        new RectInt(1390, 1143, 17, 5),
        new RectInt(1060, 1145, 22, 1),
        new RectInt(720, 1146, 295, 26),
        new RectInt(1040, 1146, 42, 1),
        new RectInt(1062, 1147, 20, 1),
        new RectInt(1414, 1147, 26, 121),
        new RectInt(1062, 1148, 23, 6),
        new RectInt(600, 1150, 48, 217),
        new RectInt(1063, 1154, 22, 8),
        new RectInt(1063, 1162, 19, 13),
        new RectInt(720, 1172, 296, 14),
        new RectInt(1064, 1175, 18, 13),
        new RectInt(720, 1186, 297, 1),
        new RectInt(720, 1187, 298, 1),
        new RectInt(720, 1188, 362, 2),
        new RectInt(720, 1190, 339, 17),
        new RectInt(1065, 1190, 17, 7),
        new RectInt(1065, 1197, 20, 12),
        new RectInt(720, 1207, 17, 6),
        new RectInt(783, 1207, 23, 3),
        new RectInt(902, 1207, 157, 1),
        new RectInt(1154, 1207, 14, 1),
        new RectInt(1221, 1207, 57, 63),
        new RectInt(1053, 1208, 6, 1),
        new RectInt(1065, 1209, 16, 23),
        new RectInt(654, 1210, 40, 65),
        new RectInt(697, 1213, 40, 11),
        new RectInt(740, 1213, 18, 11),
        new RectInt(1020, 1214, 14, 1),
        new RectInt(1020, 1215, 19, 38),
        new RectInt(697, 1224, 61, 21),
        new RectInt(1065, 1232, 17, 21),
        new RectInt(697, 1245, 40, 7),
        new RectInt(739, 1245, 19, 7),
        new RectInt(697, 1252, 36, 2),
        new RectInt(931, 1252, 9, 1),
        new RectInt(788, 1253, 18, 2),
        new RectInt(932, 1253, 8, 2),
        new RectInt(959, 1253, 9, 3),
        new RectInt(1006, 1253, 11, 3),
        new RectInt(1026, 1253, 13, 3),
        new RectInt(1065, 1253, 16, 3),
        new RectInt(697, 1254, 19, 24),
        new RectInt(719, 1254, 14, 1),
        new RectInt(875, 1254, 24, 1),
        new RectInt(719, 1255, 237, 1),
        new RectInt(719, 1256, 430, 17),
        new RectInt(1408, 1268, 32, 7),
        new RectInt(1272, 1270, 6, 6),
        new RectInt(719, 1273, 234, 1),
        new RectInt(1020, 1273, 129, 2),
        new RectInt(719, 1274, 18, 3),
        new RectInt(785, 1274, 16, 3),
        new RectInt(804, 1274, 13, 3),
        new RectInt(875, 1274, 78, 1),
        new RectInt(1152, 1274, 13, 1),
        new RectInt(1201, 1274, 14, 2),
        new RectInt(875, 1275, 14, 2),
        new RectInt(892, 1275, 14, 2),
        new RectInt(939, 1275, 14, 2),
        new RectInt(1020, 1275, 145, 1),
        new RectInt(1397, 1275, 43, 5),
        new RectInt(1020, 1276, 258, 5),
        new RectInt(694, 1278, 22, 8),
        new RectInt(1373, 1280, 67, 1),
        new RectInt(1020, 1281, 420, 13),
        new RectInt(697, 1286, 19, 46),
        new RectInt(1020, 1294, 248, 4),
        new RectInt(1274, 1294, 166, 44),
        new RectInt(1020, 1298, 130, 41),
        new RectInt(1152, 1298, 12, 3),
        new RectInt(1202, 1298, 66, 1),
        new RectInt(1202, 1299, 23, 1),
        new RectInt(1259, 1299, 9, 2),
        new RectInt(1202, 1300, 11, 1),
        new RectInt(1216, 1300, 9, 1),
        new RectInt(694, 1332, 22, 16),
        new RectInt(1273, 1338, 167, 6),
        new RectInt(1020, 1339, 58, 1),
        new RectInt(1032, 1340, 40, 6),
        new RectInt(1192, 1344, 248, 1),
        new RectInt(1093, 1345, 347, 1),
        new RectInt(999, 1346, 441, 1),
        new RectInt(959, 1347, 481, 18),
        new RectInt(697, 1348, 19, 12),
        new RectInt(697, 1360, 15, 1),
        new RectInt(698, 1361, 14, 5),
        new RectInt(853, 1365, 587, 1),
        new RectInt(698, 1366, 742, 1),
        new RectInt(600, 1367, 840, 13),
        new RectInt(1038, 1145, 27, 37), // 1F SouthMid 电梯右半等待区（连通楼梯厅与东侧走廊）
        new RectInt(1037, 493, 26, 37),  // 1F NorthMid 电梯右半等待区（连通楼梯厅与东侧走廊）
    };

// 1F 一级结构墙（由 conv 2.png 5x5 开运算提取，共 171 段，高 3.5m）
    static readonly RectInt[] OuterWalls1 =
    {
        new RectInt(716, 167, 108, 1),
        new RectInt(818, 167, 6, 50),
        new RectInt(617, 168, 207, 5),
        new RectInt(618, 168, 5, 264),
        new RectInt(617, 169, 1, 129),
        new RectInt(617, 173, 113, 1),
        new RectInt(704, 211, 91, 6),
        new RectInt(704, 211, 6, 27),
        new RectInt(808, 211, 16, 6),
        new RectInt(1019, 230, 23, 1),
        new RectInt(1057, 230, 99, 5),
        new RectInt(1150, 230, 5, 136),
        new RectInt(1155, 230, 1, 39),
        new RectInt(840, 231, 63, 1),
        new RectInt(938, 231, 104, 5),
        new RectInt(1382, 231, 30, 1),
        new RectInt(1407, 231, 6, 136),
        new RectInt(703, 232, 15, 6),
        new RectInt(736, 232, 167, 5),
        new RectInt(1277, 232, 136, 5),
        new RectInt(1057, 235, 65, 1),
        new RectInt(736, 237, 25, 1),
        new RectInt(1277, 237, 47, 1),
        new RectInt(1276, 246, 6, 97),
        new RectInt(1149, 262, 1, 104),
        new RectInt(623, 291, 1, 141),
        new RectInt(889, 360, 6, 75),
        new RectInt(985, 360, 41, 1),
        new RectInt(1107, 360, 48, 6),
        new RectInt(1278, 360, 20, 1),
        new RectInt(889, 361, 138, 5),
        new RectInt(1277, 361, 136, 5),
        new RectInt(889, 366, 54, 1),
        new RectInt(1288, 366, 124, 1),
        new RectInt(618, 426, 36, 6),
        new RectInt(649, 426, 1, 184),
        new RectInt(650, 426, 4, 334),
        new RectInt(689, 428, 6, 131),
        new RectInt(712, 429, 183, 5),
        new RectInt(1018, 430, 131, 6),
        new RectInt(1018, 430, 6, 45),
        new RectInt(1130, 430, 6, 22),
        new RectInt(758, 434, 135, 1),
        new RectInt(654, 446, 1, 314),
        new RectInt(1130, 483, 6, 48),
        new RectInt(1319, 493, 90, 6),
        new RectInt(1319, 493, 5, 136),
        new RectInt(1324, 493, 1, 37),
        new RectInt(1424, 505, 1, 101),
        new RectInt(1425, 505, 5, 111),
        new RectInt(1318, 510, 1, 118),
        new RectInt(1130, 525, 26, 6),
        new RectInt(1149, 525, 1, 28),
        new RectInt(1150, 525, 6, 171),
        new RectInt(1055, 538, 6, 22),
        new RectInt(689, 554, 34, 5),
        new RectInt(739, 554, 192, 5),
        new RectInt(948, 554, 113, 5),
        new RectInt(755, 559, 73, 1),
        new RectInt(948, 559, 74, 1),
        new RectInt(1430, 587, 1, 29),
        new RectInt(1347, 622, 61, 1),
        new RectInt(1318, 623, 90, 5),
        new RectInt(1319, 628, 33, 1),
        new RectInt(1273, 685, 6, 108),
        new RectInt(1276, 685, 46, 1),
        new RectInt(1273, 686, 144, 5),
        new RectInt(1410, 686, 6, 106),
        new RectInt(1416, 688, 1, 12),
        new RectInt(974, 691, 182, 1),
        new RectInt(1326, 691, 36, 1),
        new RectInt(1366, 691, 51, 1),
        new RectInt(803, 692, 353, 4),
        new RectInt(803, 692, 6, 67),
        new RectInt(803, 696, 327, 1),
        new RectInt(803, 697, 79, 1),
        new RectInt(708, 754, 101, 1),
        new RectInt(650, 755, 159, 4),
        new RectInt(651, 759, 111, 1),
        new RectInt(1306, 788, 6, 34),
        new RectInt(1393, 791, 6, 30),
        new RectInt(1305, 806, 1, 14),
        new RectInt(1364, 815, 35, 1),
        new RectInt(1305, 816, 94, 5),
        new RectInt(1307, 821, 15, 1),
        new RectInt(1177, 881, 109, 6),
        new RectInt(1280, 881, 1, 27),
        new RectInt(1281, 881, 1, 121),
        new RectInt(1282, 881, 4, 138),
        new RectInt(1015, 882, 138, 6),
        new RectInt(1015, 882, 7, 22),
        new RectInt(1147, 882, 5, 74),
        new RectInt(1409, 882, 6, 73),
        new RectInt(886, 883, 69, 1),
        new RectInt(949, 883, 6, 51),
        new RectInt(649, 884, 72, 5),
        new RectInt(650, 884, 3, 483),
        new RectInt(653, 884, 1, 398),
        new RectInt(654, 884, 1, 152),
        new RectInt(740, 884, 24, 5),
        new RectInt(776, 884, 179, 5),
        new RectInt(1015, 888, 35, 1),
        new RectInt(702, 889, 12, 1),
        new RectInt(1286, 892, 1, 126),
        new RectInt(1146, 893, 1, 63),
        new RectInt(649, 902, 1, 465),
        new RectInt(1176, 911, 6, 80),
        new RectInt(955, 914, 1, 19),
        new RectInt(949, 927, 29, 6),
        new RectInt(997, 927, 26, 6),
        new RectInt(1408, 934, 1, 21),
        new RectInt(1146, 967, 6, 51),
        new RectInt(1287, 990, 1, 28),
        new RectInt(891, 1012, 132, 5),
        new RectInt(891, 1012, 6, 73),
        new RectInt(1106, 1013, 46, 5),
        new RectInt(1178, 1013, 110, 5),
        new RectInt(911, 1017, 112, 1),
        new RectInt(1178, 1018, 105, 1),
        new RectInt(715, 1079, 5, 134),
        new RectInt(825, 1079, 72, 1),
        new RectInt(720, 1080, 1, 27),
        new RectInt(737, 1080, 160, 5),
        new RectInt(1104, 1081, 49, 1),
        new RectInt(1149, 1081, 5, 134),
        new RectInt(1015, 1082, 140, 5),
        new RectInt(1015, 1082, 6, 47),
        new RectInt(1154, 1083, 1, 27),
        new RectInt(1015, 1087, 95, 1),
        new RectInt(1148, 1094, 1, 120),
        new RectInt(714, 1118, 1, 95),
        new RectInt(1408, 1141, 1, 109),
        new RectInt(1409, 1141, 4, 127),
        new RectInt(1278, 1142, 68, 1),
        new RectInt(1278, 1142, 6, 139),
        new RectInt(1407, 1142, 1, 16),
        new RectInt(1278, 1143, 112, 5),
        new RectInt(1413, 1147, 1, 121),
        new RectInt(1342, 1148, 47, 1),
        new RectInt(648, 1150, 1, 216),
        new RectInt(1059, 1190, 6, 25),
        new RectInt(737, 1207, 46, 6),
        new RectInt(806, 1207, 96, 1),
        new RectInt(1168, 1207, 51, 1),
        new RectInt(1215, 1207, 6, 69),
        new RectInt(806, 1208, 247, 1),
        new RectInt(1147, 1208, 74, 5),
        new RectInt(806, 1209, 259, 4),
        new RectInt(894, 1213, 171, 1),
        new RectInt(1148, 1213, 34, 1),
        new RectInt(1034, 1214, 31, 1),
        new RectInt(1215, 1270, 57, 6),
        new RectInt(1353, 1274, 44, 1),
        new RectInt(1278, 1275, 119, 5),
        new RectInt(1280, 1280, 93, 1),
        new RectInt(1268, 1294, 5, 50),
        new RectInt(1273, 1294, 1, 44),
        new RectInt(1267, 1331, 1, 13),
        new RectInt(1177, 1338, 96, 1),
        new RectInt(1078, 1339, 195, 1),
        new RectInt(953, 1340, 6, 25),
        new RectInt(982, 1340, 50, 1),
        new RectInt(1072, 1340, 201, 4),
        new RectInt(953, 1341, 79, 5),
        new RectInt(1072, 1344, 120, 1),
        new RectInt(1072, 1345, 21, 1),
        new RectInt(953, 1346, 46, 1),
        new RectInt(913, 1359, 46, 1),
        new RectInt(712, 1360, 247, 5),
        new RectInt(648, 1361, 50, 6),
        new RectInt(712, 1365, 141, 1),
        new RectInt(1015, 1146, 6, 42),  // 1F SouthMid 电梯井西墙
        new RectInt(1015, 1146, 23, 3),  // 1F SouthMid 左半电梯井北侧隔墙
        new RectInt(1015, 1182, 50, 8),  // 1F SouthMid 电梯井与等待区南墙
        new RectInt(1017, 494, 6, 42),   // 1F NorthMid 电梯井西墙
        new RectInt(1017, 494, 20, 3),   // 1F NorthMid 左半电梯井北侧隔墙
        new RectInt(1017, 530, 44, 8),   // 1F NorthMid 电梯井与等待区南墙
    };

    static readonly RectInt[] OutdoorStairs1 =
    {
        // 2F 室外双向楼梯落至 1F 地面的踏步轮廓（纯视觉无碰撞体，便于在 1F 识别上下 2F 入口）
        new RectInt(1274, 172, 109, 18), // 东北室外梯
        new RectInt(1174, 556, 22, 132), // 东中室外梯
        new RectInt(608, 771, 82, 79),   // 西侧大台阶（下段）
        new RectInt(1307, 820, 101, 23), // 东侧室外梯
        new RectInt(1085, 1017, 66, 69), // 南中大台阶
        new RectInt(759, 1141, 105, 38), // 中庭室外梯
        new RectInt(1437, 1152, 20, 90), // 东南室外梯
    };

    static readonly RectInt[] ExtraWalls1 =
    {
        // ---- 1F 楼梯二级墙 ----
        new RectInt(691, 235, 2, 76),
        new RectInt(691, 236, 11, 1),
        new RectInt(1019, 236, 1, 18),
        new RectInt(1081, 236, 2, 64),
        new RectInt(822, 237, 2, 63),
        new RectInt(756, 238, 2, 62),
        new RectInt(1019, 274, 1, 26),
        new RectInt(747, 298, 17, 2),
        new RectInt(813, 298, 75, 2),
        new RectInt(1019, 298, 41, 2),
        new RectInt(1073, 298, 17, 2),
        new RectInt(691, 299, 33, 2),
        new RectInt(1060, 436, 2, 59),
        new RectInt(822, 560, 2, 42),
        new RectInt(950, 560, 3, 18),
        new RectInt(1016, 560, 3, 42),
        new RectInt(757, 591, 2, 11),
        new RectInt(951, 591, 2, 11),
        new RectInt(748, 601, 32, 1),
        new RectInt(801, 601, 29, 1),
        new RectInt(947, 601, 27, 1),
        new RectInt(998, 601, 25, 1),
        new RectInt(1080, 888, 3, 63),
        new RectInt(691, 889, 3, 63),
        new RectInt(756, 889, 1, 63),
        new RectInt(1039, 925, 44, 2),
        new RectInt(716, 927, 41, 2),
        new RectInt(1020, 933, 2, 19),
        new RectInt(714, 950, 2, 12),
        new RectInt(1020, 950, 28, 2),
        new RectInt(1071, 950, 19, 1),
        new RectInt(692, 951, 32, 1),
        new RectInt(747, 951, 13, 1),
        new RectInt(1060, 1088, 2, 56),
        new RectInt(822, 1213, 1, 41),
        new RectInt(748, 1252, 39, 2),
        new RectInt(806, 1252, 24, 2),
        new RectInt(953, 1275, 66, 1),
        new RectInt(953, 1275, 1, 64),

        // ---- 1F 厕所二级墙 ----
        new RectInt(765, 298, 18, 2),
        new RectInt(1091, 298, 17, 2),
        new RectInt(1124, 298, 24, 2),
        new RectInt(795, 299, 17, 2),
        new RectInt(1081, 553, 2, 25),
        new RectInt(1081, 558, 68, 2),
        new RectInt(887, 559, 1, 43),
        new RectInt(1081, 591, 2, 11),
        new RectInt(831, 601, 45, 1),
        new RectInt(1081, 601, 68, 2),
        new RectInt(797, 889, 2, 63),
        new RectInt(864, 889, 2, 63),
        new RectInt(1091, 950, 16, 1),
        new RectInt(1127, 950, 18, 1),
        new RectInt(793, 951, 30, 1),
        new RectInt(838, 951, 30, 1),
        new RectInt(1081, 1209, 65, 2),
        new RectInt(1081, 1209, 2, 22),
        new RectInt(928, 1214, 2, 40),
        new RectInt(1149, 1215, 2, 45),
        new RectInt(1082, 1246, 1, 9),
        new RectInt(831, 1253, 43, 1),
        new RectInt(899, 1253, 32, 1),
        new RectInt(1081, 1253, 70, 2),
    };

    static readonly RectInt[] RoomWalls1 =
    {
        new RectInt(787, 173, 1, 37),
        new RectInt(691, 312, 2, 115),
        new RectInt(904, 321, 103, 2),
        new RectInt(956, 321, 51, 1),
        new RectInt(1019, 321, 1, 38),
        new RectInt(728, 322, 61, 2),
        new RectInt(801, 322, 76, 1),
        new RectInt(802, 322, 2, 106),
        new RectInt(889, 322, 2, 37),
        new RectInt(954, 322, 1, 38),
        new RectInt(1107, 322, 23, 2),
        new RectInt(1121, 322, 2, 37),
        new RectInt(715, 323, 2, 105),
        new RectInt(1019, 345, 7, 1),
        new RectInt(1044, 345, 5, 1),
        new RectInt(1046, 360, 1, 5),
        new RectInt(697, 428, 1, 6),
        new RectInt(1081, 529, 48, 1),
        new RectInt(1081, 540, 2, 12),
        new RectInt(715, 559, 2, 194),
        new RectInt(927, 559, 2, 43),
        new RectInt(1040, 559, 2, 43),
        new RectInt(757, 560, 2, 9),
        new RectInt(1059, 560, 1, 42),
        new RectInt(715, 601, 8, 1),
        new RectInt(740, 601, 7, 1),
        new RectInt(901, 601, 32, 1),
        new RectInt(1037, 601, 23, 1),
        new RectInt(816, 622, 58, 2),
        new RectInt(901, 622, 72, 2),
        new RectInt(999, 622, 71, 2),
        new RectInt(1097, 623, 40, 2),
        new RectInt(765, 624, 39, 1),
        new RectInt(803, 624, 1, 67),
        new RectInt(886, 624, 2, 67),
        new RectInt(1083, 624, 1, 66),
        new RectInt(985, 627, 2, 63),
        new RectInt(731, 647, 54, 2),
        new RectInt(950, 934, 2, 19),
        new RectInt(771, 951, 21, 1),
        new RectInt(881, 951, 54, 1),
        new RectInt(714, 963, 2, 115),
        new RectInt(736, 972, 55, 2),
        new RectInt(736, 972, 2, 30),
        new RectInt(800, 972, 3, 107),
        new RectInt(816, 972, 61, 2),
        new RectInt(903, 972, 38, 2),
        new RectInt(952, 972, 2, 39),
        new RectInt(966, 972, 55, 2),
        new RectInt(1020, 972, 2, 39),
        new RectInt(799, 973, 5, 1),
        new RectInt(891, 973, 2, 38),
        new RectInt(1106, 973, 17, 1),
        new RectInt(1122, 973, 1, 39),
        new RectInt(1045, 995, 4, 2),
        new RectInt(1020, 996, 7, 1),
        new RectInt(736, 1015, 66, 1),
        new RectInt(736, 1030, 2, 39),
        new RectInt(1081, 1095, 2, 38),
        new RectInt(1082, 1145, 65, 2),
        new RectInt(1082, 1162, 2, 34),
        new RectInt(694, 1210, 19, 2),
        new RectInt(694, 1210, 2, 67),
        new RectInt(737, 1213, 2, 10),
        new RectInt(758, 1213, 2, 10),
        new RectInt(956, 1214, 2, 41),
        new RectInt(1017, 1214, 2, 41),
        new RectInt(1039, 1215, 2, 40),
        new RectInt(1062, 1215, 2, 40),
        new RectInt(758, 1244, 2, 8),
        new RectInt(737, 1245, 1, 9),
        new RectInt(1039, 1250, 1, 5),
        new RectInt(733, 1252, 14, 2),
        new RectInt(940, 1252, 18, 2),
        new RectInt(968, 1253, 37, 2),
        new RectInt(1017, 1253, 8, 2),
        new RectInt(1039, 1253, 25, 2),
        new RectInt(716, 1254, 2, 105),
        new RectInt(1149, 1261, 2, 13),
        new RectInt(737, 1274, 47, 2),
        new RectInt(801, 1274, 2, 85),
        new RectInt(817, 1274, 57, 2),
        new RectInt(1165, 1274, 35, 1),
        new RectInt(654, 1275, 42, 2),
        new RectInt(889, 1275, 2, 84),
        new RectInt(906, 1275, 32, 1),
        new RectInt(694, 1286, 2, 45),
        new RectInt(1150, 1298, 1, 40),
        new RectInt(1164, 1298, 37, 2),
        new RectInt(1225, 1299, 33, 1),
        new RectInt(1213, 1300, 2, 37),
        new RectInt(694, 1348, 2, 12),
    };

    static FloorSpec Spec1()
    {
        return new FloorSpec
        {
            Name = "1",
            Y = 0.0f,
            Scene = "Assets/Scenes/Floor1.unity",
            ImageHint = "conv 2",
            Rooms = BuildRooms1(),
            // 1F 的墙不按房间矩形砌，直接用从图纸墙线提取的表（门洞就是图纸上的缺口）。
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            ExtraWalls = ConcatRects(ExtraWalls1, RoomWalls1),
            Corridors = Corridors1,
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls1,
            OuterWallHeight = 3.5f,
            Elevators = new[]
            {
                new Vector2Int(1078, 968),
                new Vector2Int(1051, 1164),
                new Vector2Int(1078, 317),
                new Vector2Int(1050, 512),
            },
            ElevatorShafts = new RectInt[0],
            OutdoorStairs = OutdoorStairs1,
            ExtraStairs = new[]
            {
                new ExtraStairLanding { Key = "StairsOutdoorNE", Point = new Vector2Int(1388, 181) },
                new ExtraStairLanding { Key = "StairsOutdoorEastMid", Point = new Vector2Int(1185, 694) },
                new ExtraStairLanding { Key = "StairsOutdoorWest", Point = new Vector2Int(649, 765) },
                new ExtraStairLanding { Key = "StairsOutdoorEast", Point = new Vector2Int(1315, 848) },
                new ExtraStairLanding { Key = "StairsOutdoorSouthMid", Point = new Vector2Int(1118, 1026) },
                new ExtraStairLanding { Key = "StairsOutdoorCourt", Point = new Vector2Int(872, 1160) },
                new ExtraStairLanding { Key = "StairsOutdoorSE", Point = new Vector2Int(1432, 1246) },
            },
            Mask = new RectInt(610, 160, 1440 - 610, 1375 - 160),
            ProbeStart = new Vector2Int(670, 500),
            // 1F 北塔与广场之间在图纸上就是一道通长实墙（y691-697, x803-1153），
            // 南北塔在 1F 不连通；验证路线改在北塔内部。
            ProbeEnd = new Vector2Int(1050, 650),
            ProbeA = new Vector2Int(670, 500),
            // 1F 南北塔不连通（y691-697 通长实墙），配对探针只能落在北塔内；
            // 南塔 1F 的落点由 4F-8F 那套场景单独验证。
            ProbeB = new Vector2Int(1050, 650),
            // 南塔 1F 与北塔不连通，房间可达性从南塔自己的入口另起一个起点。
            CheckStarts = new[] { new Vector2Int(1240, 1312) },
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 260.0f,
            Bounds = new RectInt(620, 170, 1425 - 620, 1370 - 170),
        };
    }

    public static void BuildAndVerify1F()
    {
        Build(Spec1());
    }

    [MenuItem("Nav/Build 1F")]
    public static void BuildFromMenu1F()
    {
        BuildAndVerify1F();
    }

    // 2F 米色连廊区域（与 OuterWalls2 / BeigeWalls2 实际渲染边界零重叠贴合，跨室外楼梯保持连续）。
    static readonly RectInt[] Corridors2 =
    {
        new RectInt(1214, 164, 60, 1),
        new RectInt(1217, 168, 160, 1),
        new RectInt(1378, 168, 4, 1),
        new RectInt(1408, 168, 4, 1),
        new RectInt(1424, 168, 24, 1),
        new RectInt(1449, 168, 7, 1),
        new RectInt(1217, 169, 54, 3),
        new RectInt(1217, 172, 166, 18),
        new RectInt(1412, 172, 48, 21),
        new RectInt(1217, 190, 58, 3),
        new RectInt(1217, 193, 243, 30),
        new RectInt(615, 163, 208, 61),
        new RectInt(615, 224, 30, 1),
        new RectInt(651, 224, 175, 1),
        new RectInt(1217, 223, 57, 3),
        new RectInt(1236, 226, 38, 1),
        new RectInt(1242, 227, 32, 2),
        new RectInt(615, 225, 29, 5),
        new RectInt(1242, 229, 39, 1),
        new RectInt(1236, 230, 3, 1),
        new RectInt(1242, 230, 35, 1),
        new RectInt(1242, 231, 36, 1),
        new RectInt(1242, 232, 35, 64),
        new RectInt(1242, 296, 36, 59),
        new RectInt(1242, 355, 39, 3),
        new RectInt(1236, 357, 3, 1),
        new RectInt(1081, 358, 3, 2),
        new RectInt(1242, 358, 36, 3),
        new RectInt(1060, 360, 3, 1),
        new RectInt(1064, 360, 20, 1),
        new RectInt(1058, 361, 23, 1),
        new RectInt(1082, 361, 196, 1),
        new RectInt(1062, 362, 216, 1),
        new RectInt(1420, 223, 40, 141),
        new RectInt(1062, 363, 219, 1),
        new RectInt(1341, 363, 73, 1),
        new RectInt(1349, 364, 20, 1),
        new RectInt(824, 364, 31, 2),
        new RectInt(615, 230, 30, 137),
        new RectInt(824, 366, 64, 1),
        new RectInt(1062, 364, 216, 4),
        new RectInt(807, 367, 81, 1),
        new RectInt(807, 368, 85, 1),
        new RectInt(1058, 368, 220, 1),
        new RectInt(1345, 365, 24, 13),
        new RectInt(1345, 378, 3, 2),
        new RectInt(1372, 364, 88, 17),
        new RectInt(615, 367, 70, 14),
        new RectInt(1344, 380, 4, 1),
        new RectInt(1344, 381, 116, 1),
        new RectInt(615, 381, 76, 2),
        new RectInt(615, 383, 74, 1),
        new RectInt(1063, 369, 215, 34),
        new RectInt(1345, 382, 115, 23),
        new RectInt(1151, 406, 17, 1),
        new RectInt(615, 384, 73, 24),
        new RectInt(1345, 405, 3, 3),
        new RectInt(1414, 405, 46, 3),
        new RectInt(615, 408, 74, 2),
        new RectInt(615, 410, 76, 1),
        new RectInt(615, 411, 77, 2),
        new RectInt(1345, 408, 65, 13),
        new RectInt(1063, 403, 85, 19),
        new RectInt(1413, 408, 47, 14),
        new RectInt(1058, 422, 90, 1),
        new RectInt(615, 413, 71, 12),
        new RectInt(1410, 424, 53, 1),
        new RectInt(807, 369, 83, 57),
        new RectInt(1063, 423, 85, 5),
        new RectInt(615, 428, 40, 1),
        new RectInt(807, 429, 83, 1),
        new RectInt(657, 425, 29, 39),
        new RectInt(1058, 428, 90, 62),
        new RectInt(1151, 407, 13, 99),
        new RectInt(1151, 506, 17, 1),
        new RectInt(1151, 507, 167, 1),
        new RectInt(1063, 490, 85, 20),
        new RectInt(1320, 486, 144, 25),
        new RectInt(1063, 510, 86, 1),
        new RectInt(1063, 511, 401, 22),
        new RectInt(1058, 533, 406, 1),
        new RectInt(1062, 534, 402, 15),
        new RectInt(1058, 549, 23, 1),
        new RectInt(1154, 549, 310, 3),
        new RectInt(1065, 550, 16, 2),
        new RectInt(1160, 552, 304, 1),
        new RectInt(1175, 553, 289, 1),
        new RectInt(1175, 554, 20, 2),
        new RectInt(657, 464, 31, 101),
        new RectInt(657, 565, 37, 2),
        new RectInt(657, 567, 38, 1),
        new RectInt(657, 568, 37, 24),
        new RectInt(657, 592, 38, 1),
        new RectInt(657, 593, 37, 1),
        new RectInt(657, 594, 38, 1),
        new RectInt(657, 595, 37, 2),
        new RectInt(657, 597, 38, 1),
        new RectInt(657, 598, 36, 1),
        new RectInt(1321, 554, 143, 69),
        new RectInt(1460, 623, 4, 3),
        new RectInt(1404, 626, 6, 1),
        new RectInt(1460, 626, 3, 1),
        new RectInt(1412, 623, 46, 58),
        new RectInt(1404, 681, 54, 1),
        new RectInt(1174, 556, 22, 132),
        new RectInt(1174, 688, 23, 1),
        new RectInt(1404, 688, 5, 1),
        new RectInt(1173, 689, 23, 1),
        new RectInt(657, 599, 30, 92),
        new RectInt(1174, 690, 21, 1),
        new RectInt(657, 691, 149, 1),
        new RectInt(1176, 691, 15, 1),
        new RectInt(1184, 692, 3, 1),
        new RectInt(1460, 704, 3, 2),
        new RectInt(657, 692, 145, 60),
        new RectInt(657, 754, 145, 1),
        new RectInt(608, 771, 82, 4),
        new RectInt(607, 775, 83, 1),
        new RectInt(605, 776, 85, 1),
        new RectInt(1404, 784, 5, 1),
        new RectInt(1415, 682, 43, 109),
        new RectInt(1404, 791, 54, 2),
        new RectInt(1408, 793, 50, 23),
        new RectInt(1306, 816, 152, 1),
        new RectInt(1305, 817, 103, 1),
        new RectInt(1279, 818, 28, 2),
        new RectInt(1275, 820, 133, 1),
        new RectInt(1278, 821, 130, 22),
        new RectInt(692, 850, 584, 1),
        new RectInt(1278, 843, 29, 10),
        new RectInt(608, 777, 82, 77),
        new RectInt(1310, 845, 98, 9),
        new RectInt(692, 853, 615, 1),
        new RectInt(608, 854, 699, 22),
        new RectInt(608, 876, 376, 1),
        new RectInt(672, 877, 312, 1),
        new RectInt(1170, 876, 23, 3),
        new RectInt(672, 878, 19, 2),
        new RectInt(1405, 942, 3, 1),
        new RectInt(1404, 943, 4, 1),
        new RectInt(1410, 817, 48, 129),
        new RectInt(1286, 876, 21, 71),
        new RectInt(1409, 946, 49, 1),
        new RectInt(1286, 947, 172, 37),
        new RectInt(1286, 984, 121, 1),
        new RectInt(1286, 985, 23, 1),
        new RectInt(1311, 985, 56, 1),
        new RectInt(1286, 986, 22, 2),
        new RectInt(1311, 988, 3, 1),
        new RectInt(1409, 984, 49, 8),
        new RectInt(1275, 980, 5, 31),
        new RectInt(1286, 988, 23, 29),
        new RectInt(1067, 1016, 5, 1),
        new RectInt(608, 877, 39, 141),
        new RectInt(697, 1017, 15, 1),
        new RectInt(1062, 1017, 92, 1),
        new RectInt(1275, 1017, 34, 1),
        new RectInt(608, 1018, 40, 1),
        new RectInt(697, 1018, 195, 1),
        new RectInt(1059, 1018, 23, 1),
        new RectInt(608, 1019, 105, 2),
        new RectInt(808, 1019, 80, 2),
        new RectInt(1370, 985, 37, 47),
        new RectInt(1366, 1032, 41, 1),
        new RectInt(1367, 1033, 3, 1),
        new RectInt(1376, 1033, 16, 1),
        new RectInt(1062, 1019, 20, 53),
        new RectInt(1059, 1072, 23, 1),
        new RectInt(608, 1021, 280, 56),
        new RectInt(1062, 1073, 20, 7),
        new RectInt(759, 1080, 129, 1),
        new RectInt(759, 1081, 7, 1),
        new RectInt(1085, 1018, 66, 68),
        new RectInt(1059, 1080, 23, 6),
        new RectInt(1311, 1096, 3, 2),
        new RectInt(1402, 1097, 5, 1),
        new RectInt(1311, 1098, 96, 1),
        new RectInt(1409, 992, 53, 109),
        new RectInt(1278, 1018, 31, 83),
        new RectInt(759, 1082, 3, 53),
        new RectInt(1278, 1101, 184, 34),
        new RectInt(1275, 1135, 187, 1),
        new RectInt(1384, 1136, 78, 1),
        new RectInt(1384, 1137, 75, 1),
        new RectInt(1384, 1138, 51, 1),
        new RectInt(864, 1139, 4, 2),
        new RectInt(608, 1077, 148, 65),
        new RectInt(1059, 1086, 92, 56),
        new RectInt(1459, 1138, 3, 4),
        new RectInt(759, 1141, 109, 1),
        new RectInt(1459, 1142, 4, 1),
        new RectInt(1062, 1142, 89, 20),
        new RectInt(608, 1142, 260, 25),
        new RectInt(608, 1167, 262, 1),
        new RectInt(608, 1168, 260, 8),
        new RectInt(1062, 1162, 152, 15),
        new RectInt(608, 1176, 261, 1),
        new RectInt(608, 1177, 260, 1),
        new RectInt(608, 1178, 176, 1),
        new RectInt(791, 1178, 75, 1),
        new RectInt(866, 1179, 3, 1),
        new RectInt(760, 1182, 6, 2),
        new RectInt(1065, 1177, 149, 22),
        new RectInt(608, 1179, 149, 20),
        new RectInt(760, 1198, 6, 1),
        new RectInt(608, 1199, 158, 1),
        new RectInt(1062, 1199, 152, 1),
        new RectInt(685, 1200, 29, 2),
        new RectInt(1064, 1200, 150, 2),
        new RectInt(1064, 1202, 17, 2),
        new RectInt(713, 1205, 53, 1),
        new RectInt(1437, 1138, 20, 104),
        new RectInt(1154, 1202, 60, 49),
        new RectInt(1148, 1251, 66, 1),
        new RectInt(1150, 1252, 64, 1),
        new RectInt(1152, 1253, 62, 1),
        new RectInt(1150, 1254, 64, 1),
        new RectInt(1152, 1255, 62, 12),
        new RectInt(1151, 1267, 63, 1),
        new RectInt(1152, 1268, 62, 1),
        new RectInt(1148, 1269, 66, 1),
        new RectInt(1152, 1270, 62, 2),
        new RectInt(1152, 1272, 66, 2),
        new RectInt(1416, 1139, 19, 136),
        new RectInt(1152, 1274, 122, 1),
        new RectInt(1385, 1274, 6, 1),
        new RectInt(1392, 1274, 19, 1),
        new RectInt(1148, 1275, 126, 1),
        new RectInt(1385, 1275, 50, 1),
        new RectInt(1148, 1276, 3, 1),
        new RectInt(1154, 1276, 121, 1),
        new RectInt(1280, 1276, 155, 1),
        new RectInt(1154, 1277, 281, 42),
        new RectInt(1154, 1319, 231, 3),
        new RectInt(1410, 1319, 25, 3),
        new RectInt(1411, 1322, 24, 13),
        new RectInt(608, 1200, 37, 136),
        new RectInt(1154, 1322, 232, 16),
        new RectInt(1411, 1335, 22, 3),
        new RectInt(608, 1338, 37, 1),
        new RectInt(1156, 1338, 230, 1),
        new RectInt(1154, 1339, 117, 1),
        new RectInt(1274, 1339, 112, 25),
        new RectInt(1411, 1338, 51, 27),
        new RectInt(1274, 1364, 4, 1),
        new RectInt(1279, 1364, 104, 1),
        new RectInt(1416, 1365, 40, 1),
    };

    // 2F 连廊浅色虚线穿过的位置：9 处室外楼梯（边界贴合周边墙体内沿，不切分 NavMesh）
    static readonly RectInt[] OutdoorStairs2 =
    {
        new RectInt(1274, 172, 109, 18),    // 1. 201 北侧室外楼梯
        new RectInt(1348, 381, 24, 24),     // 2. 201 东南角室外楼梯
        new RectInt(1174, 556, 22, 132),    // 3. 北塔东侧向下室外楼梯
        new RectInt(608, 771, 82, 79),      // 4. 最西侧室外大台阶（仅接南塔）
        new RectInt(1307, 820, 101, 23),    // 5. 202 南侧室外楼梯
        new RectInt(1370, 984, 37, 48),     // 6. 东侧中庭小室外楼梯
        new RectInt(1085, 1017, 66, 69),    // 7. 南塔中庭东侧向下室外楼梯
        new RectInt(759, 1141, 105, 38),    // 8. 南塔中庭南侧室外楼梯
        new RectInt(1437, 1152, 20, 90),    // 9. 204 东侧外沿室外楼梯
    };

    static readonly RectInt[] OuterWalls2 =
    {
        new RectInt(1274, 223, 146, 6),
        new RectInt(644, 225, 509, 5),
        new RectInt(1084, 317, 22, 44),
        new RectInt(1278, 358, 142, 5),
        new RectInt(801, 360, 23, 7),
        new RectInt(645, 361, 46, 6),
        new RectInt(888, 362, 174, 6),
        new RectInt(1015, 423, 48, 5),
        new RectInt(1015, 490, 26, 43),  // 2F NorthMid 仅封左半电梯井，右半开放为等待区
        new RectInt(1015, 528, 48, 5),   // 2F NorthMid 等待区南墙
        new RectInt(1081, 549, 73, 6),
        new RectInt(802, 550, 263, 5),
        new RectInt(1274, 682, 141, 6),
        new RectInt(687, 685, 467, 6),
        new RectInt(1273, 784, 18, 6),
        new RectInt(1305, 784, 78, 6),
        new RectInt(1396, 785, 19, 6),
        new RectInt(1193, 876, 92, 6),
        new RectInt(647, 877, 25, 6),
        new RectInt(691, 878, 479, 4),
        new RectInt(1083, 968, 21, 43),
        new RectInt(1082, 1011, 204, 6),
        new RectInt(648, 1012, 49, 7),
        new RectInt(712, 1013, 350, 5),
        new RectInt(1015, 1073, 47, 7),
        new RectInt(1275, 1136, 109, 6),
        new RectInt(1015, 1142, 26, 39), // 2F SouthMid 仅封左半电梯井，右半开放为等待区
        new RectInt(1015, 1175, 47, 6),  // 2F SouthMid 等待区南墙
        new RectInt(645, 1200, 40, 6),
        new RectInt(714, 1200, 350, 5),
        new RectInt(1081, 1202, 73, 6),
        new RectInt(977, 1270, 175, 5),
        new RectInt(1274, 1271, 110, 5),
        new RectInt(646, 1359, 309, 5),
        new RectInt(645, 224, 6, 142),
        new RectInt(645, 1200, 6, 164),
        new RectInt(647, 878, 6, 140),
        new RectInt(685, 361, 6, 20),
        new RectInt(687, 599, 6, 91),
        new RectInt(688, 413, 4, 152),
        new RectInt(802, 361, 5, 194),
        new RectInt(844, 224, 6, 73),
        new RectInt(950, 1272, 6, 92),
        new RectInt(984, 224, 24, 8),
        new RectInt(1014, 224, 6, 74),
        new RectInt(1015, 423, 6, 109),
        new RectInt(1015, 1073, 6, 108),
        new RectInt(1058, 1175, 4, 31),  // 2F SouthMid 仅保留等待区南侧以下墙段
        new RectInt(1148, 549, 6, 141),
        new RectInt(1148, 1202, 6, 49),
        new RectInt(1149, 225, 5, 136),
        new RectInt(1274, 682, 5, 138),
        new RectInt(1275, 1136, 5, 141),
        new RectInt(1280, 876, 6, 141),
        new RectInt(1305, 223, 6, 19),
        new RectInt(1305, 257, 7, 77),
        new RectInt(1305, 345, 7, 19),
        new RectInt(1377, 1168, 6, 77),
        new RectInt(1378, 1136, 6, 18),
        new RectInt(1378, 1258, 7, 18),
        new RectInt(1409, 682, 6, 109),
        new RectInt(1411, 1139, 5, 136),
        new RectInt(1414, 223, 6, 141),
    };

    static readonly RectInt[] ExtraWalls2 =
    {
        new RectInt(1033, 269, 53, 3),
        new RectInt(707, 270, 53, 3),
        new RectInt(688, 294, 38, 3),
        new RectInt(746, 294, 17, 3),
        new RectInt(815, 294, 8, 3),
        new RectInt(1021, 295, 33, 3),
        new RectInt(1077, 295, 12, 3),
        new RectInt(751, 552, 50, 3),
        new RectInt(751, 562, 9, 4),
        new RectInt(757, 597, 71, 2),
        new RectInt(951, 597, 69, 3),
        new RectInt(706, 921, 53, 3),
        new RectInt(1032, 921, 54, 2),
        new RectInt(691, 945, 34, 3),
        new RectInt(745, 945, 14, 3),
        new RectInt(1018, 945, 32, 4),
        new RectInt(1069, 945, 20, 3),
        new RectInt(736, 1248, 92, 3),
        new RectInt(957, 1339, 25, 3),
        new RectInt(691, 231, 3, 66),
        new RectInt(691, 883, 3, 27),
        new RectInt(691, 925, 3, 23),
        new RectInt(736, 1206, 3, 14),
        new RectInt(736, 1241, 3, 10),
        new RectInt(757, 231, 3, 66),
        new RectInt(757, 552, 3, 14),
        new RectInt(757, 587, 3, 12),
        new RectInt(757, 883, 2, 65),
        new RectInt(758, 1206, 3, 11),
        new RectInt(758, 1239, 3, 12),
        new RectInt(820, 231, 3, 66),
        new RectInt(822, 556, 2, 43),
        new RectInt(822, 1206, 3, 45),
        new RectInt(951, 556, 3, 8),
        new RectInt(951, 587, 3, 13),
        new RectInt(977, 1276, 2, 66),
        new RectInt(1017, 556, 3, 44),
        new RectInt(1018, 883, 3, 66),
        new RectInt(1059, 1081, 3, 60),
        new RectInt(1061, 429, 2, 60),
        new RectInt(1083, 231, 2, 67),
        new RectInt(1083, 883, 2, 65),

        // ---- 厕所二级墙 ----
        new RectInt(764, 294, 19, 3),
        new RectInt(797, 294, 17, 3),
        new RectInt(1090, 295, 17, 3),
        new RectInt(1127, 295, 21, 3),
        new RectInt(829, 597, 46, 2),
        new RectInt(901, 597, 29, 3),
        new RectInt(1081, 597, 66, 2),
        new RectInt(1090, 945, 17, 3),
        new RectInt(795, 946, 30, 2),
        new RectInt(837, 946, 29, 3),
        new RectInt(1124, 946, 32, 2),
        new RectInt(1081, 1247, 66, 3),
        new RectInt(829, 1248, 46, 3),
        new RectInt(899, 1248, 30, 3),
        new RectInt(799, 883, 3, 65),
        new RectInt(864, 883, 2, 66),
        new RectInt(927, 1206, 3, 45),
        new RectInt(928, 556, 2, 43),
        new RectInt(1081, 556, 4, 17),
        new RectInt(1081, 586, 3, 13),
        new RectInt(1081, 1209, 3, 15),
        new RectInt(1081, 1241, 4, 9),
        new RectInt(1153, 883, 3, 68),
    };

    static readonly RectInt[] BeigeWalls2 =
    {
        new RectInt(613, 160, 211, 2),
        new RectInt(1214, 165, 59, 2),
        new RectInt(1271, 169, 111, 2),
        new RectInt(1408, 169, 53, 2),
        new RectInt(1275, 190, 136, 2),
        new RectInt(1214, 227, 26, 2),
        new RectInt(1107, 358, 40, 2),
        new RectInt(1155, 358, 86, 2),
        new RectInt(855, 364, 31, 1),
        new RectInt(1348, 378, 23, 2),
        new RectInt(1149, 403, 130, 2),
        new RectInt(1348, 405, 65, 2),
        new RectInt(1410, 422, 52, 1),
        new RectInt(612, 425, 43, 2),
        new RectInt(808, 426, 82, 2),
        new RectInt(1318, 483, 148, 2),
        new RectInt(1149, 508, 170, 2),
        new RectInt(1160, 553, 14, 2),
        new RectInt(1195, 554, 125, 1),
        new RectInt(1318, 623, 93, 2),
        new RectInt(655, 752, 149, 1),
        new RectInt(1307, 818, 101, 1),
        new RectInt(1307, 843, 102, 1),
        new RectInt(690, 851, 587, 1),
        new RectInt(984, 876, 185, 1),
        new RectInt(1307, 944, 101, 2),
        new RectInt(1308, 986, 61, 1),
        new RectInt(713, 1019, 94, 1),
        new RectInt(756, 1077, 134, 2),
        new RectInt(1309, 1099, 99, 1),
        new RectInt(756, 1138, 107, 2),
        new RectInt(1151, 1159, 65, 2),
        new RectInt(757, 1179, 108, 2),
        new RectInt(1214, 1269, 60, 2),
        new RectInt(1385, 1319, 24, 2),
        new RectInt(1433, 1335, 31, 2),
        new RectInt(605, 1336, 38, 1),
        new RectInt(1150, 1340, 123, 1),
        new RectInt(1271, 1365, 116, 2),
        new RectInt(1408, 1366, 56, 2),
        new RectInt(605, 777, 2, 561),
        new RectInt(613, 160, 1, 268),
        new RectInt(655, 425, 1, 329),
        new RectInt(686, 413, 1, 50),
        new RectInt(690, 771, 1, 82),
        new RectInt(693, 538, 1, 26),
        new RectInt(756, 1078, 2, 63),
        new RectInt(757, 1180, 2, 18),
        new RectInt(802, 692, 1, 62),
        new RectInt(823, 160, 1, 63),
        new RectInt(888, 1019, 2, 61),
        new RectInt(890, 369, 1, 60),
        new RectInt(1059, 534, 2, 14),
        new RectInt(1059, 1019, 2, 52),
        new RectInt(1060, 369, 2, 52),
        new RectInt(1063, 1177, 1, 21),
        new RectInt(1082, 1018, 2, 67),
        new RectInt(1148, 403, 2, 106),
        new RectInt(1151, 1018, 2, 143),
        new RectInt(1151, 1276, 2, 65),
        new RectInt(1172, 553, 1, 135),
        new RectInt(1196, 554, 1, 133),
        new RectInt(1214, 165, 2, 60),
        new RectInt(1214, 1159, 2, 112),
        new RectInt(1239, 227, 2, 133),
        new RectInt(1271, 1339, 2, 28),
        new RectInt(1276, 821, 1, 30),
        new RectInt(1276, 1018, 1, 116),
        new RectInt(1278, 364, 1, 40),
        new RectInt(1307, 843, 2, 103),
        new RectInt(1309, 985, 1, 114),
        new RectInt(1318, 483, 1, 27),
        new RectInt(1318, 554, 2, 71),
        new RectInt(1367, 985, 2, 46),
        new RectInt(1369, 364, 2, 16),
        new RectInt(1386, 1319, 1, 48),
        new RectInt(1407, 984, 1, 116),
        new RectInt(1408, 817, 1, 128),
        new RectInt(1409, 169, 2, 23),
        new RectInt(1409, 1335, 1, 33),
        new RectInt(1410, 405, 2, 18),
        new RectInt(1410, 623, 1, 57),
        new RectInt(1435, 1138, 1, 199),
        new RectInt(1457, 1138, 1, 103),
        new RectInt(1458, 623, 1, 368),
        new RectInt(1460, 168, 1, 255),
        new RectInt(1462, 711, 1, 430),
        new RectInt(1462, 1335, 2, 33),
        new RectInt(1464, 483, 2, 142),
    };

    // 2F 有房间号区域对应的二级墙（68 段，高 2.5m，保留所有门洞开口）
    // 2F 室内可行走白色区域（排除墙外、被墙包围天井及仅靠楼梯连通的悬空区）
    static readonly RectInt[] IndoorCorridors2 =
    {
        new RectInt(1281, 229, 24, 1),
        new RectInt(1020, 230, 64, 1),
        new RectInt(1277, 230, 28, 1),
        new RectInt(1278, 231, 27, 1),
        new RectInt(1277, 232, 28, 10),
        new RectInt(1277, 242, 35, 15),
        new RectInt(1277, 257, 28, 39),
        new RectInt(651, 294, 9, 3),
        new RectInt(784, 295, 13, 3),
        new RectInt(727, 296, 19, 2),
        new RectInt(1278, 296, 27, 38),
        new RectInt(651, 297, 37, 1),
        new RectInt(824, 297, 190, 1),
        new RectInt(1055, 297, 22, 2),
        new RectInt(1108, 297, 19, 2),
        new RectInt(651, 298, 370, 1),
        new RectInt(651, 299, 498, 16),
        new RectInt(651, 315, 106, 46),
        new RectInt(760, 315, 389, 1),
        new RectInt(760, 316, 8, 3),
        new RectInt(813, 316, 9, 3),
        new RectInt(825, 316, 40, 1),
        new RectInt(892, 316, 10, 3),
        new RectInt(941, 316, 11, 3),
        new RectInt(955, 316, 13, 3),
        new RectInt(1006, 316, 11, 3),
        new RectInt(1020, 316, 129, 1),
        new RectInt(825, 317, 30, 43),
        new RectInt(858, 317, 7, 2),
        new RectInt(1020, 317, 64, 41),
        new RectInt(1132, 317, 17, 3),
        new RectInt(1123, 320, 26, 38),
        new RectInt(1278, 334, 34, 11),
        new RectInt(1278, 345, 27, 10),
        new RectInt(1281, 355, 24, 3),
        new RectInt(1020, 358, 61, 2),
        new RectInt(824, 360, 31, 4),
        new RectInt(1020, 360, 40, 1),
        new RectInt(691, 361, 22, 2),
        new RectInt(1020, 361, 38, 1),
        new RectInt(691, 363, 24, 12),
        new RectInt(691, 375, 21, 8),
        new RectInt(689, 383, 23, 1),
        new RectInt(688, 384, 24, 24),
        new RectInt(689, 408, 23, 2),
        new RectInt(691, 410, 21, 1),
        new RectInt(692, 411, 20, 33),
        new RectInt(692, 444, 23, 11),
        new RectInt(692, 455, 21, 4),
        new RectInt(692, 459, 23, 12),
        new RectInt(692, 471, 20, 67),
        new RectInt(695, 538, 17, 17),
        new RectInt(1065, 552, 16, 3),
        new RectInt(695, 555, 40, 10),
        new RectInt(928, 555, 112, 1),
        new RectInt(1065, 555, 17, 1),
        new RectInt(931, 556, 20, 45),
        new RectInt(1021, 556, 19, 44),
        new RectInt(1065, 556, 16, 18),
        new RectInt(694, 565, 41, 1),
        new RectInt(694, 566, 57, 1),
        new RectInt(695, 567, 62, 1),
        new RectInt(694, 568, 63, 24),
        new RectInt(1065, 574, 17, 12),
        new RectInt(1065, 586, 16, 13),
        new RectInt(695, 592, 62, 1),
        new RectInt(694, 593, 63, 1),
        new RectInt(695, 594, 62, 1),
        new RectInt(694, 595, 63, 2),
        new RectInt(955, 595, 62, 2),
        new RectInt(695, 597, 62, 1),
        new RectInt(693, 598, 64, 2),
        new RectInt(876, 599, 25, 1),
        new RectInt(1043, 599, 38, 1),
        new RectInt(693, 600, 208, 1),
        new RectInt(1021, 600, 127, 1),
        new RectInt(693, 601, 455, 17),
        new RectInt(693, 618, 11, 3),
        new RectInt(744, 618, 13, 3),
        new RectInt(760, 618, 10, 3),
        new RectInt(843, 618, 28, 1),
        new RectInt(941, 618, 29, 2),
        new RectInt(1038, 618, 25, 2),
        new RectInt(1138, 618, 10, 2),
        new RectInt(843, 619, 12, 2),
        new RectInt(858, 619, 13, 2),
        new RectInt(941, 620, 11, 1),
        new RectInt(954, 620, 16, 1),
        new RectInt(1038, 620, 12, 1),
        new RectInt(1291, 784, 14, 6),
        new RectInt(1383, 784, 21, 1),
        new RectInt(1383, 785, 13, 5),
        new RectInt(1279, 790, 117, 1),
        new RectInt(1279, 791, 125, 2),
        new RectInt(1279, 793, 129, 23),
        new RectInt(1279, 816, 27, 1),
        new RectInt(1279, 817, 26, 1),
        new RectInt(1170, 879, 23, 3),
        new RectInt(672, 880, 19, 2),
        new RectInt(672, 882, 88, 1),
        new RectInt(1154, 882, 42, 1),
        new RectInt(653, 883, 38, 28),
        new RectInt(695, 883, 62, 1),
        new RectInt(1157, 883, 39, 17),
        new RectInt(1157, 900, 36, 52),
        new RectInt(653, 911, 39, 14),
        new RectInt(653, 925, 38, 24),
        new RectInt(760, 946, 9, 2),
        new RectInt(867, 946, 15, 2),
        new RectInt(938, 946, 15, 2),
        new RectInt(956, 946, 11, 2),
        new RectInt(1007, 946, 11, 2),
        new RectInt(826, 947, 11, 2),
        new RectInt(1108, 947, 16, 2),
        new RectInt(726, 948, 19, 1),
        new RectInt(760, 948, 35, 1),
        new RectInt(867, 948, 86, 1),
        new RectInt(956, 948, 62, 1),
        new RectInt(1051, 948, 18, 1),
        new RectInt(653, 949, 184, 1),
        new RectInt(867, 949, 151, 1),
        new RectInt(1051, 949, 102, 1),
        new RectInt(653, 950, 500, 2),
        new RectInt(653, 952, 540, 15),
        new RectInt(653, 967, 104, 1),
        new RectInt(760, 967, 258, 1),
        new RectInt(1043, 967, 110, 1),
        new RectInt(1156, 967, 37, 28),
        new RectInt(653, 968, 70, 1),
        new RectInt(749, 968, 8, 2),
        new RectInt(760, 968, 10, 2),
        new RectInt(811, 968, 11, 2),
        new RectInt(825, 968, 10, 3),
        new RectInt(879, 968, 9, 3),
        new RectInt(891, 968, 61, 1),
        new RectInt(954, 968, 12, 2),
        new RectInt(1007, 968, 11, 2),
        new RectInt(1043, 968, 20, 2),
        new RectInt(1104, 968, 49, 1),
        new RectInt(653, 969, 60, 43),
        new RectInt(715, 969, 8, 1),
        new RectInt(891, 969, 11, 2),
        new RectInt(942, 969, 10, 2),
        new RectInt(1133, 969, 20, 2),
        new RectInt(1021, 970, 42, 1),
        new RectInt(1021, 971, 62, 31),
        new RectInt(1122, 971, 31, 40),
        new RectInt(1156, 995, 40, 16),
        new RectInt(1021, 1002, 61, 11),
        new RectInt(697, 1012, 16, 1),
        new RectInt(697, 1013, 15, 4),
        new RectInt(1062, 1013, 20, 3),
        new RectInt(1062, 1016, 5, 1),
        new RectInt(1072, 1016, 10, 1),
        new RectInt(1384, 1139, 27, 15),
        new RectInt(1377, 1154, 34, 14),
        new RectInt(1383, 1168, 28, 77),
        new RectInt(685, 1205, 28, 1),
        new RectInt(927, 1205, 4, 1),
        new RectInt(1019, 1205, 21, 45),
        new RectInt(1062, 1205, 19, 1),
        new RectInt(651, 1206, 85, 46),
        new RectInt(1063, 1206, 18, 2),
        new RectInt(1063, 1208, 19, 1),
        new RectInt(1063, 1209, 18, 16),
        new RectInt(1063, 1225, 19, 16),
        new RectInt(1063, 1241, 18, 10),
        new RectInt(1377, 1245, 34, 13),
        new RectInt(740, 1247, 18, 1),
        new RectInt(931, 1247, 8, 4),
        new RectInt(974, 1247, 10, 3),
        new RectInt(1008, 1247, 8, 3),
        new RectInt(876, 1249, 23, 3),
        new RectInt(974, 1250, 66, 1),
        new RectInt(931, 1251, 217, 1),
        new RectInt(651, 1252, 499, 1),
        new RectInt(651, 1253, 501, 1),
        new RectInt(651, 1254, 499, 1),
        new RectInt(651, 1255, 501, 12),
        new RectInt(1385, 1258, 26, 16),
        new RectInt(651, 1267, 500, 1),
        new RectInt(651, 1268, 501, 1),
        new RectInt(651, 1269, 14, 3),
        new RectInt(700, 1269, 100, 1),
        new RectInt(803, 1269, 345, 1),
        new RectInt(700, 1270, 14, 2),
        new RectInt(717, 1270, 11, 3),
        new RectInt(790, 1270, 10, 3),
        new RectInt(803, 1270, 13, 3),
        new RectInt(876, 1270, 26, 1),
        new RectInt(940, 1270, 37, 2),
        new RectInt(876, 1271, 13, 2),
        new RectInt(892, 1271, 10, 2),
        new RectInt(940, 1272, 10, 1),
        new RectInt(956, 1272, 21, 1),
        new RectInt(1041, 1141, 23, 34), // 2F SouthMid 电梯右半等待区
        new RectInt(1041, 490, 23, 43),  // 2F NorthMid 电梯右半等待区
    };

    static readonly RectInt[] RoomWalls2 =
    {
        new RectInt(660, 294, 27, 2),
        new RectInt(850, 294, 163, 2),
        new RectInt(757, 315, 2, 47),
        new RectInt(768, 316, 44, 2),
        new RectInt(822, 316, 2, 43),
        new RectInt(865, 316, 26, 2),
        new RectInt(888, 316, 3, 45),
        new RectInt(902, 316, 38, 2),
        new RectInt(952, 316, 2, 45),
        new RectInt(968, 316, 37, 2),
        new RectInt(1017, 316, 2, 45),
        new RectInt(855, 317, 2, 46),
        new RectInt(1106, 317, 25, 2),
        new RectInt(1120, 317, 2, 40),
        new RectInt(713, 361, 87, 1),
        new RectInt(712, 375, 2, 68),
        new RectInt(713, 455, 88, 3),
        new RectInt(712, 471, 2, 83),
        new RectInt(712, 552, 38, 2),
        new RectInt(735, 552, 2, 13),
        new RectInt(1040, 555, 2, 44),
        new RectInt(1062, 555, 2, 43),
        new RectInt(735, 563, 15, 2),
        new RectInt(1040, 597, 24, 1),
        new RectInt(704, 618, 39, 2),
        new RectInt(757, 618, 2, 66),
        new RectInt(770, 618, 72, 2),
        new RectInt(871, 618, 69, 2),
        new RectInt(970, 618, 67, 2),
        new RectInt(1063, 618, 74, 1),
        new RectInt(855, 619, 2, 65),
        new RectInt(952, 620, 1, 64),
        new RectInt(1050, 620, 2, 64),
        new RectInt(953, 882, 2, 66),
        new RectInt(1193, 900, 2, 94),
        new RectInt(769, 946, 25, 1),
        new RectInt(882, 946, 55, 1),
        new RectInt(967, 946, 39, 1),
        new RectInt(757, 967, 2, 45),
        new RectInt(1018, 967, 24, 2),
        new RectInt(1153, 967, 2, 43),
        new RectInt(723, 968, 25, 1),
        new RectInt(770, 968, 40, 1),
        new RectInt(822, 968, 2, 44),
        new RectInt(835, 968, 43, 2),
        new RectInt(888, 968, 2, 44),
        new RectInt(952, 968, 1, 44),
        new RectInt(966, 968, 40, 1),
        new RectInt(1018, 968, 2, 44),
        new RectInt(1063, 968, 19, 2),
        new RectInt(713, 969, 1, 43),
        new RectInt(902, 969, 39, 1),
        new RectInt(1104, 969, 28, 1),
        new RectInt(1120, 969, 1, 41),
        new RectInt(985, 1205, 2, 44),
        new RectInt(1016, 1205, 2, 44),
        new RectInt(1040, 1205, 3, 45),
        new RectInt(1060, 1206, 2, 44),
        new RectInt(939, 1247, 34, 3),
        new RectInt(984, 1247, 23, 2),
        new RectInt(1040, 1248, 22, 2),
        new RectInt(665, 1269, 34, 2),
        new RectInt(800, 1269, 2, 90),
        new RectInt(714, 1270, 2, 89),
        new RectInt(728, 1270, 61, 2),
        new RectInt(816, 1270, 59, 2),
        new RectInt(902, 1270, 37, 2),
        new RectInt(889, 1271, 2, 88),
    };

    static RectInt[] ConcatRects(params RectInt[][] arrays)
    {
        int total = 0;
        foreach (var arr in arrays) total += arr.Length;
        RectInt[] combined = new RectInt[total];
        int offset = 0;
        foreach (var arr in arrays)
        {
            System.Array.Copy(arr, 0, combined, offset, arr.Length);
            offset += arr.Length;
        }
        return combined;
    }

    static FloorSpec Spec2()
    {
        return new FloorSpec
        {
            Name = "2",
            Y = 4.8f,
            Scene = "Assets/Scenes/Floor2.unity",
            ImageHint = "conv 3",
            Rooms = BuildRooms2(),
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            ExtraWalls = ConcatRects(ExtraWalls2, BeigeWalls2, RoomWalls2),
            Corridors = ConcatRects(Corridors2, IndoorCorridors2),
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls2,
            OuterWallHeight = 3.5f,
            Elevators = new[]
            {
                new Vector2Int(1079, 992),
                new Vector2Int(1052, 1158),
                new Vector2Int(1079, 340),
                new Vector2Int(1052, 511),
            },
            ElevatorShafts = new RectInt[0],
            OutdoorStairs = OutdoorStairs2,
            ExtraStairs = new[]
            {
                new ExtraStairLanding { Key = "StairsOutdoorNE", Point = new Vector2Int(1268, 181) },
                new ExtraStairLanding { Key = "StairsOutdoorEastMid", Point = new Vector2Int(1185, 550) },
                new ExtraStairLanding { Key = "StairsOutdoorWest", Point = new Vector2Int(649, 858) },
                new ExtraStairLanding { Key = "StairsOutdoorEast", Point = new Vector2Int(1414, 831) },
                new ExtraStairLanding { Key = "StairsOutdoorSouthMid", Point = new Vector2Int(1118, 1094) },
                new ExtraStairLanding { Key = "StairsOutdoorCourt", Point = new Vector2Int(752, 1160) },
                new ExtraStairLanding { Key = "StairsOutdoorSE", Point = new Vector2Int(1446, 1146) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpN", Point = new Vector2Int(1376, 401) },
                new ExtraStairLanding { Key = "StairsOutdoorSouthUp", Point = new Vector2Int(1130, 1056) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpM", Point = new Vector2Int(1284, 1045) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpS", Point = new Vector2Int(1388, 1012) },
            },
            Mask = new RectInt(600, 155, 1470 - 600, 1400 - 155),
            ProbeStart = new Vector2Int(1100, 450),
            ProbeEnd = new Vector2Int(1300, 1300),
            ProbeA = new Vector2Int(630, 900),
            ProbeB = new Vector2Int(1430, 600),
            CheckStarts = new Vector2Int[0],
            PairMinMeters = 12.0f,
            LengthMin = 40.0f,
            LengthMax = 300.0f,
            Bounds = new RectInt(610, 165, 1460 - 610, 1390 - 165),
        };
    }

static readonly RectInt[] OutdoorStairs3 =
    {
        new RectInt(610, 709, 77, 149),
        new RectInt(1277, 394, 89, 25),
        new RectInt(1111, 1032, 39, 19),
        new RectInt(1259, 1032, 17, 56),
        new RectInt(1368, 1020, 41, 69),
    };

    static readonly RectInt[] BeigeWalls3 =
    {
        new RectInt(607, 114, 3, 747),
        new RectInt(757, 117, 3, 122),
        new RectInt(1240, 308, 35, 3),
        new RectInt(1239, 312, 2, 297),
        new RectInt(1277, 372, 2, 22),
        new RectInt(803, 379, 3, 184),
        new RectInt(1278, 420, 2, 275),
        new RectInt(1159, 610, 83, 3),
        new RectInt(804, 664, 63, 3),
        new RectInt(864, 668, 2, 29),
        new RectInt(800, 670, 2, 8),
        new RectInt(800, 689, 3, 11),
        new RectInt(1159, 701, 84, 2),
        new RectInt(1240, 704, 2, 181),
        new RectInt(1309, 835, 4, 279),
        new RectInt(648, 891, 39, 3),
        new RectInt(646, 893, 3, 138),
        new RectInt(1150, 893, 3, 134),
        new RectInt(801, 981, 41, 3),
        new RectInt(855, 981, 34, 3),
        new RectInt(800, 983, 2, 43),
        new RectInt(886, 984, 2, 42),
        new RectInt(1365, 1020, 2, 89),
        new RectInt(1409, 1020, 2, 135),
        new RectInt(647, 1028, 41, 2),
        new RectInt(1082, 1030, 26, 2),
        new RectInt(1262, 1030, 16, 1),
        new RectInt(1150, 1032, 2, 21),
        new RectInt(1276, 1032, 2, 56),
        new RectInt(1058, 1033, 3, 54),
        new RectInt(1239, 1034, 3, 138),
        new RectInt(1256, 1034, 2, 54),
        new RectInt(1086, 1041, 25, 3),
        new RectInt(1084, 1042, 3, 129),
        new RectInt(1110, 1051, 42, 2),
        new RectInt(1057, 1095, 4, 100),
        new RectInt(1312, 1110, 56, 3),
        new RectInt(1085, 1172, 158, 3),
        new RectInt(1154, 1221, 117, 3),
        new RectInt(1413, 1283, 23, 3),
        new RectInt(1433, 1287, 2, 65),
        new RectInt(1389, 1334, 21, 2),
        new RectInt(1406, 1337, 3, 42),
        new RectInt(1434, 1348, 30, 3),
        new RectInt(1461, 1352, 3, 26),
        new RectInt(1407, 1379, 58, 2),
    };

    static readonly RectInt[] Corridors3 =
    {
        new RectInt(705, 113, 49, 1),
        new RectInt(640, 114, 120, 1),
        new RectInt(611, 115, 149, 2),
        new RectInt(611, 117, 146, 122),
        new RectInt(611, 239, 77, 4),
        new RectInt(1281, 247, 126, 64),
        new RectInt(1276, 311, 131, 1),
        new RectInt(611, 243, 76, 82),
        new RectInt(611, 325, 85, 3),
        new RectInt(611, 328, 81, 24),
        new RectInt(611, 352, 77, 1),
        new RectInt(611, 353, 81, 3),
        new RectInt(1242, 312, 165, 58),
        new RectInt(1242, 370, 37, 2),
        new RectInt(611, 356, 77, 23),
        new RectInt(695, 378, 112, 1),
        new RectInt(1242, 372, 35, 47),
        new RectInt(1242, 419, 39, 1),
        new RectInt(611, 379, 192, 184),
        new RectInt(611, 563, 77, 5),
        new RectInt(611, 568, 76, 19),
        new RectInt(611, 587, 82, 3),
        new RectInt(611, 590, 78, 2),
        new RectInt(611, 592, 79, 16),
        new RectInt(1242, 420, 36, 190),
        new RectInt(611, 608, 80, 5),
        new RectInt(1243, 610, 35, 4),
        new RectInt(611, 613, 79, 3),
        new RectInt(1152, 614, 126, 3),
        new RectInt(611, 616, 78, 1),
        new RectInt(611, 617, 82, 3),
        new RectInt(1156, 617, 122, 8),
        new RectInt(1157, 625, 121, 4),
        new RectInt(1153, 629, 125, 3),
        new RectInt(803, 668, 61, 1),
        new RectInt(802, 669, 62, 1),
        new RectInt(803, 670, 61, 9),
        new RectInt(799, 679, 65, 3),
        new RectInt(803, 682, 61, 4),
        new RectInt(799, 686, 65, 3),
        new RectInt(1158, 632, 120, 63),
        new RectInt(1158, 695, 117, 2),
        new RectInt(804, 689, 60, 9),
        new RectInt(804, 698, 63, 1),
        new RectInt(1158, 697, 116, 4),
        new RectInt(1244, 701, 30, 3),
        new RectInt(611, 620, 76, 89),
        new RectInt(1281, 702, 127, 102),
        new RectInt(1243, 704, 31, 100),
        new RectInt(1243, 804, 165, 24),
        new RectInt(1243, 828, 35, 6),
        new RectInt(1243, 834, 69, 1),
        new RectInt(1243, 835, 66, 50),
        new RectInt(1286, 885, 23, 7),
        new RectInt(1150, 892, 129, 1),
        new RectInt(650, 895, 37, 69),
        new RectInt(650, 964, 44, 3),
        new RectInt(650, 967, 40, 8),
        new RectInt(650, 975, 41, 2),
        new RectInt(650, 977, 39, 2),
        new RectInt(650, 979, 44, 3),
        new RectInt(803, 985, 83, 41),
        new RectInt(1154, 893, 125, 134),
        new RectInt(650, 982, 38, 46),
        new RectInt(1260, 1027, 19, 3),
        new RectInt(1285, 892, 24, 142),
        new RectInt(1241, 1033, 18, 1),
        new RectInt(1062, 1033, 49, 8),
        new RectInt(1062, 1041, 24, 1),
        new RectInt(1279, 1034, 30, 55),
        new RectInt(1243, 1034, 13, 55),
        new RectInt(1259, 1088, 17, 1),
        new RectInt(1062, 1042, 22, 52),
        new RectInt(1058, 1094, 26, 1),
        new RectInt(1368, 1089, 41, 21),
        new RectInt(1369, 1110, 40, 4),
        new RectInt(1243, 1089, 66, 26),
        new RectInt(1314, 1114, 95, 1),
        new RectInt(1243, 1115, 166, 37),
        new RectInt(1382, 1152, 27, 3),
        new RectInt(1243, 1152, 29, 3),
        new RectInt(1382, 1155, 24, 3),
        new RectInt(1062, 1095, 22, 77),
        new RectInt(1243, 1155, 28, 17),
        new RectInt(1244, 1172, 27, 4),
        new RectInt(1062, 1172, 23, 4),
        new RectInt(1062, 1176, 209, 20),
        new RectInt(1061, 1196, 210, 5),
        new RectInt(1064, 1201, 207, 14),
        new RectInt(1065, 1215, 206, 1),
        new RectInt(1155, 1216, 116, 5),
        new RectInt(1277, 1158, 129, 124),
        new RectInt(1388, 1282, 18, 5),
        new RectInt(1388, 1287, 45, 2),
        new RectInt(1383, 1289, 50, 3),
        new RectInt(1387, 1292, 46, 14),
        new RectInt(1383, 1306, 50, 3),
        new RectInt(1388, 1309, 45, 25),
        new RectInt(1411, 1334, 22, 3),
        new RectInt(1410, 1337, 23, 16),
        new RectInt(1436, 1352, 25, 1),
        new RectInt(1410, 1353, 51, 26),
    };

    static readonly RectInt[] RoomWalls3 ={
        new RectInt(821, 245, 2, 63),
        new RectInt(887, 245, 2, 66),
        new RectInt(953, 245, 2, 67),
        new RectInt(756, 246, 3, 36),
        new RectInt(1018, 246, 2, 61),
        new RectInt(1082, 246, 3, 35),
        new RectInt(1036, 282, 50, 4),
        new RectInt(711, 283, 49, 4),
        new RectInt(1082, 287, 3, 20),
        new RectInt(756, 288, 3, 20),
        new RectInt(1017, 308, 36, 3),
        new RectInt(1073, 308, 33, 3),
        new RectInt(1127, 308, 22, 3),
        new RectInt(694, 309, 32, 2),
        new RectInt(747, 309, 34, 2),
        new RectInt(800, 309, 24, 2),
        new RectInt(839, 309, 34, 2),
        new RectInt(905, 309, 34, 2),
        new RectInt(971, 309, 34, 2),
        new RectInt(953, 329, 2, 42),
        new RectInt(1016, 329, 3, 42),
        new RectInt(768, 330, 45, 3),
        new RectInt(835, 330, 42, 3),
        new RectInt(887, 330, 2, 41),
        new RectInt(903, 330, 37, 3),
        new RectInt(971, 330, 35, 3),
        new RectInt(756, 331, 3, 40),
        new RectInt(821, 331, 3, 40),
        new RectInt(1108, 331, 20, 2),
        new RectInt(1120, 334, 2, 37),
        new RectInt(1108, 372, 41, 3),
        new RectInt(1081, 387, 3, 39),
        new RectInt(1083, 437, 66, 2),
        new RectInt(1060, 441, 3, 62),
        new RectInt(1081, 452, 3, 36),
        new RectInt(1080, 503, 69, 3),
        new RectInt(1081, 519, 3, 36),
        new RectInt(1081, 568, 3, 18),
        new RectInt(1082, 568, 67, 2),
        new RectInt(759, 570, 1, 12),
        new RectInt(821, 570, 3, 38),
        new RectInt(925, 570, 3, 39),
        new RectInt(1016, 570, 4, 39),
        new RectInt(1040, 570, 3, 40),
        new RectInt(1059, 570, 3, 40),
        new RectInt(951, 598, 2, 15),
        new RectInt(1083, 602, 2, 8),
        new RectInt(759, 609, 117, 3),
        new RectInt(902, 610, 27, 3),
        new RectInt(952, 610, 73, 4),
        new RectInt(1083, 610, 66, 3),
        new RectInt(1040, 611, 23, 2),
        new RectInt(1082, 632, 3, 65),
        new RectInt(695, 633, 86, 3),
        new RectInt(813, 633, 42, 3),
        new RectInt(864, 633, 3, 30),
        new RectInt(880, 633, 60, 3),
        new RectInt(952, 633, 2, 64),
        new RectInt(1017, 633, 3, 64),
        new RectInt(1034, 633, 35, 3),
        new RectInt(1100, 633, 37, 3),
        new RectInt(800, 634, 3, 43),
        new RectInt(970, 634, 36, 2),
        new RectInt(778, 648, 3, 38),
        new RectInt(801, 664, 67, 3),
        new RectInt(864, 668, 3, 29),
        new RectInt(800, 687, 2, 11),
        new RectInt(695, 698, 85, 3),
        new RectInt(779, 712, 2, 38),
        new RectInt(695, 762, 84, 3),
        new RectInt(779, 777, 2, 39),
        new RectInt(695, 829, 84, 3),
        new RectInt(778, 844, 2, 35),
        new RectInt(695, 891, 86, 3),
        new RectInt(952, 892, 2, 69),
        new RectInt(801, 893, 3, 67),
        new RectInt(864, 893, 2, 64),
        new RectInt(1018, 893, 3, 65),
        new RectInt(1082, 893, 3, 39),
        new RectInt(756, 895, 3, 63),
        new RectInt(1036, 933, 50, 3),
        new RectInt(1082, 937, 3, 21),
        new RectInt(802, 958, 23, 3),
        new RectInt(839, 958, 29, 3),
        new RectInt(879, 958, 60, 3),
        new RectInt(970, 958, 81, 3),
        new RectInt(746, 959, 14, 3),
        new RectInt(1070, 959, 37, 2),
        new RectInt(1128, 959, 22, 2),
        new RectInt(695, 960, 30, 2),
        new RectInt(700, 981, 18, 3),
        new RectInt(729, 981, 61, 2),
        new RectInt(800, 981, 2, 44),
        new RectInt(801, 981, 41, 3),
        new RectInt(855, 981, 87, 3),
        new RectInt(966, 981, 40, 3),
        new RectInt(952, 982, 2, 43),
        new RectInt(1018, 982, 3, 43),
        new RectInt(1019, 982, 25, 3),
        new RectInt(1059, 982, 22, 3),
        new RectInt(1108, 982, 20, 3),
        new RectInt(714, 985, 3, 61),
        new RectInt(886, 985, 2, 40),
        new RectInt(1124, 986, 3, 39),
        new RectInt(926, 1222, 2, 40),
        new RectInt(953, 1222, 2, 43),
        new RectInt(984, 1222, 3, 41),
        new RectInt(1016, 1222, 3, 44),
        new RectInt(1041, 1222, 3, 41),
        new RectInt(1058, 1222, 3, 40),
        new RectInt(713, 1223, 3, 42),
        new RectInt(820, 1223, 3, 37),
        new RectInt(1082, 1223, 2, 18),
        new RectInt(735, 1261, 144, 4),
        new RectInt(659, 1262, 46, 3),
        new RectInt(1083, 1262, 64, 2),
        new RectInt(903, 1263, 40, 2),
        new RectInt(954, 1263, 21, 2),
        new RectInt(985, 1263, 23, 2),
        new RectInt(1041, 1263, 21, 3),
        new RectInt(714, 1283, 2, 86),
        new RectInt(800, 1283, 2, 87),
        new RectInt(887, 1283, 2, 86),
        new RectInt(665, 1284, 38, 3),
        new RectInt(729, 1284, 59, 3),
        new RectInt(817, 1284, 57, 2),
        new RectInt(902, 1284, 39, 3),
        new RectInt(952, 1284, 3, 85),
        new RectInt(969, 1284, 39, 3),
        new RectInt(1017, 1284, 3, 85),
        new RectInt(1033, 1284, 38, 3),
        new RectInt(1082, 1284, 3, 85),
        new RectInt(1270, 1306, 3, 63),
        new RectInt(1097, 1307, 41, 2),
        new RectInt(1160, 1307, 44, 2),
        new RectInt(1226, 1307, 33, 3),
        new RectInt(1284, 1307, 49, 3),
        new RectInt(1147, 1308, 3, 61),
        new RectInt(1212, 1308, 3, 61),
        new RectInt(1356, 1308, 29, 2),
        new RectInt(1342, 1309, 3, 60),
    };

static readonly RectInt[] IndoorCorridors3 =
    {
        new RectInt(782, 310, 18, 2),
        new RectInt(1107, 310, 20, 2),
        new RectInt(1054, 311, 19, 1),
        new RectInt(956, 311, 15, 1),
        new RectInt(956, 312, 193, 1),
        new RectInt(693, 312, 260, 1),
        new RectInt(693, 313, 456, 12),
        new RectInt(696, 325, 453, 3),
        new RectInt(692, 328, 457, 1),
        new RectInt(692, 329, 261, 1),
        new RectInt(956, 329, 60, 1),
        new RectInt(1020, 329, 129, 1),
        new RectInt(814, 330, 21, 1),
        new RectInt(692, 330, 76, 1),
        new RectInt(1125, 330, 24, 1),
        new RectInt(878, 330, 9, 2),
        new RectInt(1129, 331, 20, 3),
        new RectInt(692, 331, 64, 21),
        new RectInt(688, 352, 68, 1),
        new RectInt(692, 353, 64, 3),
        new RectInt(1020, 330, 60, 42),
        new RectInt(1125, 334, 24, 38),
        new RectInt(695, 356, 61, 16),
        new RectInt(1065, 372, 15, 2),
        new RectInt(1065, 374, 17, 1),
        new RectInt(1065, 375, 18, 1),
        new RectInt(1065, 376, 20, 2),
        new RectInt(1064, 378, 21, 9),
        new RectInt(1064, 387, 17, 40),
        new RectInt(1064, 427, 21, 7),
        new RectInt(1065, 434, 20, 3),
        new RectInt(1065, 437, 18, 3),
        new RectInt(1065, 440, 20, 1),
        new RectInt(1064, 441, 21, 11),
        new RectInt(1064, 452, 17, 37),
        new RectInt(1064, 489, 21, 14),
        new RectInt(1064, 503, 16, 1),
        new RectInt(1062, 504, 18, 2),
        new RectInt(1063, 506, 17, 1),
        new RectInt(1063, 507, 22, 12),
        new RectInt(1063, 519, 18, 28),
        new RectInt(1062, 547, 19, 9),
        new RectInt(1062, 556, 23, 7),
        new RectInt(1063, 563, 21, 5),
        new RectInt(1063, 568, 18, 19),
        new RectInt(694, 570, 65, 17),
        new RectInt(693, 587, 66, 3),
        new RectInt(689, 590, 70, 2),
        new RectInt(1063, 587, 21, 15),
        new RectInt(690, 592, 69, 16),
        new RectInt(929, 570, 22, 40),
        new RectInt(1063, 602, 20, 9),
        new RectInt(691, 608, 68, 5),
        new RectInt(877, 612, 25, 1),
        new RectInt(930, 610, 21, 4),
        new RectInt(1064, 611, 19, 3),
        new RectInt(690, 613, 212, 1),
        new RectInt(690, 614, 262, 1),
        new RectInt(1026, 614, 126, 1),
        new RectInt(690, 615, 462, 1),
        new RectInt(689, 616, 463, 1),
        new RectInt(693, 617, 463, 3),
        new RectInt(694, 620, 462, 5),
        new RectInt(694, 625, 463, 4),
        new RectInt(694, 629, 459, 3),
        new RectInt(1086, 632, 66, 1),
        new RectInt(694, 632, 388, 1),
        new RectInt(868, 633, 12, 1),
        new RectInt(782, 633, 31, 1),
        new RectInt(955, 633, 62, 1),
        new RectInt(856, 633, 8, 2),
        new RectInt(1086, 633, 14, 3),
        new RectInt(1138, 633, 14, 3),
        new RectInt(1070, 633, 12, 3),
        new RectInt(1021, 633, 13, 3),
        new RectInt(955, 634, 15, 2),
        new RectInt(1007, 634, 10, 2),
        new RectInt(782, 634, 18, 3),
        new RectInt(781, 637, 19, 11),
        new RectInt(782, 648, 18, 31),
        new RectInt(782, 679, 17, 3),
        new RectInt(782, 682, 20, 4),
        new RectInt(782, 686, 17, 1),
        new RectInt(781, 687, 18, 2),
        new RectInt(781, 689, 19, 23),
        new RectInt(782, 712, 18, 39),
        new RectInt(781, 751, 19, 11),
        new RectInt(780, 762, 20, 4),
        new RectInt(781, 766, 19, 11),
        new RectInt(782, 777, 18, 40),
        new RectInt(781, 817, 19, 12),
        new RectInt(780, 829, 20, 4),
        new RectInt(781, 833, 19, 58),
        new RectInt(782, 891, 18, 2),
        new RectInt(782, 893, 19, 2),
        new RectInt(760, 895, 41, 64),
        new RectInt(761, 959, 40, 2),
        new RectInt(826, 960, 13, 2),
        new RectInt(1108, 960, 20, 2),
        new RectInt(761, 961, 41, 1),
        new RectInt(955, 961, 15, 1),
        new RectInt(940, 961, 12, 1),
        new RectInt(761, 962, 389, 1),
        new RectInt(726, 962, 20, 1),
        new RectInt(694, 963, 456, 4),
        new RectInt(690, 967, 460, 8),
        new RectInt(691, 975, 459, 2),
        new RectInt(689, 977, 461, 2),
        new RectInt(694, 979, 456, 2),
        new RectInt(1007, 981, 143, 1),
        new RectInt(843, 981, 12, 1),
        new RectInt(943, 981, 23, 1),
        new RectInt(1082, 982, 23, 2),
        new RectInt(1045, 982, 14, 4),
        new RectInt(1022, 986, 61, 12),
        new RectInt(1022, 998, 62, 28),
        new RectInt(1063, 1026, 21, 4),
        new RectInt(1065, 1216, 14, 6),
        new RectInt(1062, 1222, 22, 1),
        new RectInt(715, 1222, 20, 1),
        new RectInt(1062, 1223, 20, 19),
        new RectInt(1062, 1242, 22, 20),
        new RectInt(1062, 1262, 21, 1),
        new RectInt(1063, 1263, 20, 2),
        new RectInt(717, 1223, 18, 43),
        new RectInt(1009, 1263, 7, 3),
        new RectInt(652, 1263, 7, 3),
        new RectInt(706, 1263, 7, 3),
        new RectInt(944, 1263, 9, 3),
        new RectInt(880, 1264, 23, 2),
        new RectInt(976, 1264, 9, 2),
        new RectInt(1020, 1222, 21, 45),
        new RectInt(1063, 1265, 84, 2),
        new RectInt(652, 1266, 364, 1),
        new RectInt(652, 1267, 495, 16),
        new RectInt(652, 1283, 62, 1),
        new RectInt(717, 1283, 83, 1),
        new RectInt(890, 1283, 257, 1),
        new RectInt(803, 1283, 84, 1),
        new RectInt(942, 1284, 10, 2),
        new RectInt(890, 1284, 12, 2),
        new RectInt(1072, 1284, 10, 2),
        new RectInt(956, 1284, 13, 2),
        new RectInt(1009, 1284, 8, 2),
        new RectInt(1021, 1284, 12, 2),
        new RectInt(1086, 1284, 61, 6),
        new RectInt(1153, 1289, 230, 1),
        new RectInt(1086, 1290, 297, 2),
        new RectInt(1086, 1292, 301, 14),
        new RectInt(1274, 1306, 109, 1),
        new RectInt(1086, 1306, 184, 1),
        new RectInt(1334, 1307, 49, 1),
        new RectInt(1139, 1307, 21, 1),
        new RectInt(1205, 1307, 21, 1),
        new RectInt(1260, 1307, 10, 2),
        new RectInt(1274, 1307, 10, 2),
        new RectInt(1086, 1307, 11, 2),
        new RectInt(1334, 1308, 22, 1),
        new RectInt(1041, 1156, 21, 41), // 3F SouthMid 电梯右半等待区
        new RectInt(1042, 503, 22, 43),  // 3F NorthMid 电梯右半等待区
        new RectInt(1063, 1028, 20, 7),  // 3F 南塔 E1-E2 主走廊接缝补齐（修复 y=1030..1032 断缝）
    };

    static readonly RectInt[] OuterWalls3 =
    {
        new RectInt(688, 239, 468, 6),
        new RectInt(1276, 241, 138, 6),
        new RectInt(687, 243, 6, 82),
        new RectInt(1149, 244, 9, 370),
        new RectInt(1275, 244, 6, 67),
        new RectInt(1407, 247, 7, 123),
        new RectInt(688, 356, 7, 23),
        new RectInt(1279, 370, 136, 7),
        new RectInt(689, 372, 376, 6),
        new RectInt(1058, 378, 6, 56),
        new RectInt(1017, 434, 48, 7),
        new RectInt(1016, 436, 6, 67),
        new RectInt(1056, 550, 6, 14),
        new RectInt(688, 563, 375, 7),
        new RectInt(687, 568, 7, 19),
        new RectInt(687, 620, 7, 344),
        new RectInt(1152, 632, 6, 67),
        new RectInt(1275, 695, 140, 7),
        new RectInt(1274, 697, 7, 107),
        new RectInt(802, 699, 356, 6),
        new RectInt(800, 700, 6, 193),
        new RectInt(1408, 702, 5, 126),
        new RectInt(1278, 828, 136, 6),
        new RectInt(801, 885, 485, 7),
        new RectInt(1279, 890, 6, 144),
        new RectInt(688, 982, 7, 73),
        new RectInt(800, 1026, 263, 6),
        new RectInt(1108, 1027, 152, 6),
        new RectInt(799, 1030, 6, 18),
        new RectInt(689, 1048, 117, 6),
        new RectInt(1016, 1087, 46, 7),
        new RectInt(1015, 1089, 6, 66),
        new RectInt(1272, 1152, 110, 6),
        new RectInt(1271, 1155, 6, 127),
        new RectInt(1406, 1155, 6, 132),
        new RectInt(1058, 1201, 6, 14),
        new RectInt(646, 1215, 419, 7),
        new RectInt(1079, 1216, 76, 6),
        new RectInt(645, 1219, 7, 159),
        new RectInt(1147, 1222, 6, 68),
        new RectInt(1148, 1282, 240, 7),
        new RectInt(1382, 1309, 6, 62),
        new RectInt(647, 1371, 742, 6),
    };

    static FloorSpec Spec3()
    {
        return new FloorSpec
        {
            Name = "3",
            Y = 9.6f,
            Scene = "Assets/Scenes/Floor3.unity",
            ImageHint = "conv 4",
            Rooms = BuildRooms3(),
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            ExtraWalls = ConcatRects(BeigeWalls3, RoomWalls3),
            Corridors = ConcatRects(Corridors3, IndoorCorridors3),
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls3,
            OuterWallHeight = 3.5f,
            Elevators = new[]
            {
                new Vector2Int(1078, 1005),
                new Vector2Int(1051, 1176),
                new Vector2Int(1075, 354),
                new Vector2Int(1053, 524),
            },
            ElevatorShafts = new RectInt[0],
            OutdoorStairs = OutdoorStairs3,
            ExtraStairs = new[]
            {
                new ExtraStairLanding { Key = "StairsOutdoorWest", Point = new Vector2Int(648, 700) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpN", Point = new Vector2Int(1270, 406) },
                new ExtraStairLanding { Key = "StairsOutdoorSouthUp", Point = new Vector2Int(1105, 1037) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpM", Point = new Vector2Int(1267, 1094) },
                new ExtraStairLanding { Key = "StairsOutdoorEastUpS", Point = new Vector2Int(1388, 1096) },
            },
            Mask = new RectInt(600, 155, 1470 - 600, 1400 - 155),
            ProbeStart = new Vector2Int(670, 280),
            ProbeEnd = new Vector2Int(670, 680),
            ProbeA = new Vector2Int(670, 920),
            ProbeB = new Vector2Int(670, 1340),
            // 南北两塔互不相通，房间可达性检查要给南塔一个起点。
            CheckStarts = new[] { new Vector2Int(670, 1340) },
            PairMinMeters = 12.0f,
            LengthMin = 40.0f,
            LengthMax = 300.0f,
            Bounds = new RectInt(610, 165, 1460 - 610, 1390 - 165),
        };
    }

    public static void BuildAndVerify2F()
    {
        Build(Spec2());
    }

    [MenuItem("Nav/Build 2F")]
    public static void BuildFromMenu2F()
    {
        BuildAndVerify2F();
    }

    public static void BuildAndVerify3F()
    {
        Build(Spec3());
    }

    [MenuItem("Nav/Build 3F")]
    public static void BuildFromMenu3F()
    {
        BuildAndVerify3F();
    }

    static FloorSpec Spec4()
    {
        return new FloorSpec
        {
            Name = "4",
            Y = 14.4f,
            Scene = "Assets/Scenes/Floor4.unity",
            ImageHint = "conv 5",
            Rooms = BuildRooms4(),
            ExtraWalls = ConcatRects(BeigeWalls4, StairWalls4, RestroomWalls4, RoomWalls4),
            Corridors = ConcatRects(Corridors4, IndoorCorridors4),
            Courtyards = Courtyards4,
            OuterWalls = OuterWalls4,
            OuterWallHeight = 3.5f,
            Elevators = new[]
            {
                new Vector2Int(1212, 996),
                new Vector2Int(1186, 1171),
                new Vector2Int(1213, 328),
                new Vector2Int(1188, 505),
            },
            ElevatorShafts = new[]
            {
                new RectInt(1218, 306, 25, 44),
                new RectInt(1153, 484, 22, 43),
                new RectInt(1217, 974, 25, 45),
                new RectInt(1150, 1151, 22, 41),
            },
            Mask = new RectInt(812, 205, 1300 - 812, 1360 - 205),
            ProbeStart = new Vector2Int(887, 1076),
            ProbeEnd = new Vector2Int(1257, 1077),
            ProbeA = new Vector2Int(1257, 1077),
            ProbeB = new Vector2Int(1257, 1177),
            CheckStarts = new Vector2Int[0],
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 260.0f,
            Bounds = new RectInt(816, 211, 1297 - 816, 1353 - 211),
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
        };
    }

    static FloorSpec Spec5()
    {
        return new FloorSpec
        {
            Name = "5",
            Y = 19.2f,
            Scene = "Assets/Scenes/Floor5.unity",
            ImageHint = "conv 6",
            Rooms = BuildRooms5All(),
            ExtraWalls = ConcatRects(ExtraWalls5, RestroomWalls5, RoomWalls5),
            Corridors = ConcatRects(Corridors5, IndoorCorridors5),
            Courtyards = new[] { Courtyard5, Courtyard5North },
            OuterWalls = OuterWalls5,
            OuterWallHeight = 3.5f,
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            Elevators = new[]
            {
                new Vector2Int(1220, 997),
                new Vector2Int(1192, 1175),
                new Vector2Int(1221, 319),
                new Vector2Int(1192, 497),
            },
            ElevatorShafts = new[]
            {
                new RectInt(1228, 974, 20, 47),
                new RectInt(1157, 1153, 22, 44),
                new RectInt(1227, 296, 21, 47),
                new RectInt(1155, 476, 23, 42),
            },
            // 5F 南北两塔在层内完全断开（中间 y690-876 是 198 px 的天井），
            // 掩膜必须同时覆盖两塔，否则北塔的房间根本读不到图纸。
            Mask = new RectInt(812, 195, 1300 - 812, 1360 - 195),
            ProbeStart = new Vector2Int(887, 1076),
            ProbeEnd = new Vector2Int(1257, 1077),
            ProbeA = new Vector2Int(1257, 1077),
            ProbeB = new Vector2Int(1257, 1177),
            CheckStarts = new[] { new Vector2Int(1000, 605) },
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 220.0f,
            Bounds = new RectInt(814, 200, 1299 - 814, 1362 - 200),
        };
    }

    static FloorSpec Spec6()
    {
        return new FloorSpec
        {
            Name = "6",
            Y = 24.0f,
            Scene = "Assets/Scenes/Floor6.unity",
            ImageHint = "conv 7",
            Rooms = BuildRooms6(),
            ExtraWalls = ConcatRects(ExtraWalls6, RestroomWalls6, RoomWalls6),
            Corridors = ConcatRects(Corridors6, IndoorCorridors6),
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls6,
            OuterWallHeight = 3.5f,
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            Elevators = new Vector2Int[]
            {
                new Vector2Int(1219, 998),
                new Vector2Int(1190, 1180),
            },
            ElevatorShafts = new RectInt[]
            {
                new RectInt(1225, 977, 22, 43),
                new RectInt(1155, 1155, 22, 51),
            },
            Mask = SouthTowerMask,
            ProbeStart = new Vector2Int(887, 1076),
            ProbeEnd = new Vector2Int(1257, 1077),
            ProbeA = new Vector2Int(1257, 1077),
            ProbeB = new Vector2Int(1257, 1177),
            CheckStarts = new Vector2Int[0],
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 220.0f,
            Bounds = new RectInt(814, 878, 1299 - 814, 1365 - 878),
        };
    }

    public static void BuildAndVerify()
    {
        Build(Spec6());
    }

    [MenuItem("Nav/Build 4F")]
    public static void BuildAndVerify4F()
    {
        string report;
        Run(Spec4(), out report);
        Debug.Log(report);
    }

    [MenuItem("Nav/Build 5F")]
    public static void BuildAndVerify5F()
    {
        string report;
        Run(Spec5(), out report);
        Debug.Log(report);
    }

    [MenuItem("Nav/Build 6F")]
    public static void BuildFromMenu()
    {
        BuildAndVerify();
    }

    static FloorSpec Spec7()
    {
        return new FloorSpec
        {
            Name = "7",
            Y = 28.8f,
            Scene = "Assets/Scenes/Floor7.unity",
            ImageHint = "conv 8",
            Rooms = BuildRooms7(),
            ExtraWalls = ConcatRects(ExtraWalls7, RestroomWalls7, RoomWalls7),
            Corridors = ConcatRects(Corridors7, IndoorCorridors7),
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls7,
            OuterWallHeight = 3.5f,
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            Elevators = new Vector2Int[]
            {
                new Vector2Int(1218, 998),
                new Vector2Int(1188, 1177),
            },
            ElevatorShafts = new RectInt[]
            {
                new RectInt(1224, 976, 21, 45),
                new RectInt(1154, 1155, 21, 44),
            },
            Mask = SouthTowerMask,
            ProbeStart = new Vector2Int(887, 1076),
            ProbeEnd = new Vector2Int(1257, 1077),
            ProbeA = new Vector2Int(1257, 1077),
            ProbeB = new Vector2Int(1257, 1177),
            CheckStarts = new Vector2Int[0],
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 220.0f,
            Bounds = new RectInt(814, 880, 481, 482),
        };
    }

    public static void BuildAndVerify7F()
    {
        Build(Spec7());
    }

    [MenuItem("Nav/Build 7F")]
    public static void BuildFromMenu7F()
    {
        BuildAndVerify7F();
    }

    static FloorSpec Spec8()
    {
        return new FloorSpec
        {
            Name = "8",
            Y = 33.6f,
            Scene = "Assets/Scenes/Floor8.unity",
            ImageHint = "conv 9",
            OuterWallHeight = 3.5f,
            SkipRoomWalls = true,
            WallTable = "",
            RoomWallTable = "",
            Rooms = BuildRooms8(),
            ExtraWalls = ConcatRects(ExtraWalls8, RestroomWalls8, RoomWalls8),
            Corridors = ConcatRects(Corridors8, IndoorCorridors8),
            Courtyards = new RectInt[0],
            OuterWalls = OuterWalls8,
            Elevators = new Vector2Int[]
            {
                new Vector2Int(1217, 999),
                new Vector2Int(1187, 1179),
            },
            ElevatorShafts = new RectInt[]
            {
                new RectInt(1223, 978, 20, 44),
                new RectInt(1152, 1157, 22, 44),
            },
            Mask = SouthTowerMask,
            ProbeStart = new Vector2Int(887, 1076),
            ProbeEnd = new Vector2Int(1257, 1077),
            ProbeA = new Vector2Int(1257, 1077),
            ProbeB = new Vector2Int(1257, 1177),
            CheckStarts = new Vector2Int[0],
            PairMinMeters = 12.0f,
            LengthMin = 60.0f,
            LengthMax = 220.0f,
            Bounds = new RectInt(811, 882, 484, 481),
        };
    }

    public static void BuildAndVerify8F()
    {
        Build(Spec8());
    }

    internal static FloorSpec Spec(int floor)
    {
        if (floor == 1) return Spec1();
        if (floor == 2) return Spec2();
        if (floor == 3) return Spec3();
        if (floor == 4) return Spec4();
        if (floor == 5) return Spec5();
        if (floor == 6) return Spec6();
        if (floor == 7) return Spec7();
        return Spec8();
    }

    [MenuItem("Nav/Build 8F")]
    public static void BuildFromMenu8F()
    {
        BuildAndVerify8F();
    }

    static void Build(FloorSpec spec)
    {
        bool ok = Run(spec, out string report);
        if (ok)
        {
            Debug.Log(report);
        }
        else
        {
            Debug.LogError(report);
        }

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }

    internal static bool ApplySceneAgentSettings(out string problem)
    {
        problem = string.Empty;
        UnityEngine.Object settings = UnityEditor.AI.NavMeshBuilder.navMeshSettingsObject;
        if (settings == null)
        {
            problem = "scene has no NavMeshSettings object";
            return false;
        }

        SerializedObject serialized = new SerializedObject(settings);
        SerializedProperty build = serialized.FindProperty("m_BuildSettings");
        if (build == null)
        {
            problem = "NavMeshSettings.m_BuildSettings not found";
            return false;
        }

        SerializedProperty radius = build.FindPropertyRelative("agentRadius");
        SerializedProperty height = build.FindPropertyRelative("agentHeight");
        SerializedProperty slope = build.FindPropertyRelative("agentSlope");
        SerializedProperty climb = build.FindPropertyRelative("agentClimb");
        if (radius == null || height == null || slope == null || climb == null)
        {
            problem = "NavMeshSettings build fields are incomplete";
            return false;
        }

        radius.floatValue = AgentRadius;
        height.floatValue = AgentHeight;
        slope.floatValue = AgentSlope;
        climb.floatValue = AgentClimb;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        serialized.Update();
        build = serialized.FindProperty("m_BuildSettings");
        radius = build.FindPropertyRelative("agentRadius");
        height = build.FindPropertyRelative("agentHeight");
        slope = build.FindPropertyRelative("agentSlope");
        climb = build.FindPropertyRelative("agentClimb");
        if (!Mathf.Approximately(radius.floatValue, AgentRadius) ||
            !Mathf.Approximately(height.floatValue, AgentHeight) ||
            !Mathf.Approximately(slope.floatValue, AgentSlope) ||
            !Mathf.Approximately(climb.floatValue, AgentClimb))
        {
            problem = "agent settings did not stick: radius=" +
                radius.floatValue.ToString("0.00", CultureInfo.InvariantCulture) +
                " height=" + height.floatValue.ToString("0.00", CultureInfo.InvariantCulture) +
                " slope=" + slope.floatValue.ToString("0.00", CultureInfo.InvariantCulture) +
                " climb=" + climb.floatValue.ToString("0.00", CultureInfo.InvariantCulture);
            return false;
        }

        return true;
    }

    static bool Run(FloorSpec spec, out string report)
    {
        FloorY = spec.Y;
        ScenePath = spec.Scene;
        string failTag = "FLOOR" + spec.Name + "_FAIL";
        string okTag = "FLOOR" + spec.Name + "_OK";
        report = failTag;
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
        {
            AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        ApplyMaskWindow(spec);
        if (!LoadMask(spec.ImageHint, out byte[] mask, out int maskWidth, out string loadError))
        {
            report = failTag + " " + loadError;
            return false;
        }

        PunchServiceDoors(mask, maskWidth, spec);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject root = new GameObject("Floor" + spec.Name);
        Shader shader = Shader.Find("Standard");
        if (shader == null)
        {
            report = failTag + " Standard shader not found";
            return false;
        }

        FloorGeometry geo = BuildGeometry(root, shader, spec, mask, maskWidth);
        List<Rect> walkable = geo.Walkable;
        List<string> audit = geo.Audit;
        List<DoorSpan> spans = geo.Spans;
        int doors = geo.Doors;
        Room[] rooms = geo.Rooms;
        Material wallMaterial = new Material(shader);
        wallMaterial.color = new Color(0.55f, 0.55f, 0.55f);
        BuildWalls(root.transform, wallMaterial, spec, geo);
        CreateLookDownCamera();
        CreateLight();

        GameObject demo = new GameObject("NavDemo");
        NavDemoController controller = demo.AddComponent<NavDemoController>();
        controller.floorNumber = int.Parse(spec.Name, CultureInfo.InvariantCulture);
        // 单层场景也要按本层标高设置，否则 1F-3F 的场景会按 4F 的 14.4 m 起算。
        controller.baseFloorY = spec.Y;
        controller.baseFloor = controller.floorNumber;
        controller.floorCount = 1;

        if (!ApplySceneAgentSettings(out string agentProblem))
        {
            report = failTag + " " + agentProblem;
            return false;
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        UnityEditor.AI.NavMeshBuilder.BuildNavMesh();

        NavMeshSurface surface = root.AddComponent<NavMeshSurface>();
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();

        for (int i = 0; i < geo.Landings.Count; ++i)
        {
            Landing probe = geo.Landings[i];
            float offset = NavMesh.SamplePosition(probe.Position, out NavMeshHit probeHit, 2.0f, NavMesh.AllAreas)
                ? Vector3.Distance(probe.Position, probeHit.position)
                : -1.0f;
            Debug.Log("landing probe " + probe.Key + "_F" + spec.Name + " offset=" +
                offset.ToString("0.00", CultureInfo.InvariantCulture));
        }

        Debug.Log("agent radius=" + AgentRadius.ToString("0.00", CultureInfo.InvariantCulture) +
            " height=" + AgentHeight.ToString("0.00", CultureInfo.InvariantCulture) +
            " slope=" + AgentSlope.ToString("0", CultureInfo.InvariantCulture) +
            " climb=" + AgentClimb.ToString("0.00", CultureInfo.InvariantCulture) +
            " rooms=" + rooms.Length.ToString(CultureInfo.InvariantCulture) +
            " doors=" + doors.ToString(CultureInfo.InvariantCulture));

        Vector3 start = new Vector3(PX(spec.ProbeStart.x + 0.5f), FloorY + 0.2f, PZ(spec.ProbeStart.y + 0.5f));
        Vector3 end = new Vector3(PX(spec.ProbeEnd.x + 0.5f), FloorY + 0.2f, PZ(spec.ProbeEnd.y + 0.5f));
        if (!NavMesh.SamplePosition(start, out NavMeshHit startHit, 2.0f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(end, out NavMeshHit endHit, 2.0f, NavMesh.AllAreas))
        {
            report = failTag + " SamplePosition missed the probe start or end";
            return false;
        }

        NavMeshPath path = new NavMeshPath();
        if (!NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, path) ||
            path.status != NavMeshPathStatus.PathComplete || path.corners.Length < 2)
        {
            report = failTag + " CalculatePath did not return a complete path";
            return false;
        }

        int count = NavCore.SimplifyPath(path.corners, out Vector3[] simplified, out float lengthMeters);
        if (count < 2)
        {
            report = failTag + " nav_simplify_path returned " + count.ToString(CultureInfo.InvariantCulture);
            return false;
        }

        // 一层可能不止一个天井（4F 南北塔各一个），逐段路径对每个天井都做一次穿越检查。
        float[] courtX0 = new float[spec.Courtyards.Length];
        float[] courtX1 = new float[spec.Courtyards.Length];
        float[] courtZ0 = new float[spec.Courtyards.Length];
        float[] courtZ1 = new float[spec.Courtyards.Length];
        for (int c = 0; c < spec.Courtyards.Length; ++c)
        {
            courtX0[c] = PX(spec.Courtyards[c].xMin);
            courtX1[c] = PX(spec.Courtyards[c].xMax);
            courtZ1[c] = PZ(spec.Courtyards[c].yMin);
            courtZ0[c] = PZ(spec.Courtyards[c].yMax);
        }

        float maxZ = simplified[0].z;
        float minZ = simplified[0].z;
        for (int i = 0; i < simplified.Length; ++i)
        {
            Vector3 point = simplified[i];
            if (point.z > maxZ) maxZ = point.z;
            if (point.z < minZ) minZ = point.z;
            if (!InsideAny(walkable, point, 0.35f))
            {
                report = failTag + " point left the floor: " + Format(point);
                return false;
            }

            if (i > 0)
            {
                for (int c = 0; c < spec.Courtyards.Length; ++c)
                {
                    if (SegmentHitsRect(simplified[i - 1], point, courtX0[c], courtX1[c], courtZ0[c], courtZ1[c]))
                    {
                        report = failTag + " segment crosses the courtyard: " + Format(simplified[i - 1]) + " -> " + Format(point);
                        return false;
                    }
                }
            }
        }

        if (lengthMeters < spec.LengthMin || lengthMeters > spec.LengthMax)
        {
            report = failTag + " length " + lengthMeters.ToString("0.00", CultureInfo.InvariantCulture) +
                " m is outside " + spec.LengthMin.ToString("0", CultureInfo.InvariantCulture) +
                ".." + spec.LengthMax.ToString("0", CultureInfo.InvariantCulture);
            return false;
        }

        Vector3 probeA = new Vector3(PX(spec.ProbeA.x + 0.5f), FloorY + 0.2f, PZ(spec.ProbeA.y + 0.5f));
        Vector3 probeB = new Vector3(PX(spec.ProbeB.x + 0.5f), FloorY + 0.2f, PZ(spec.ProbeB.y + 0.5f));
        NavMeshPath between = new NavMeshPath();
        if (!NavMesh.CalculatePath(probeA, probeB, NavMesh.AllAreas, between) ||
            between.status != NavMeshPathStatus.PathComplete)
        {
            report = failTag + " the two paired probes are not both reachable";
            return false;
        }

        float betweenMeters = 0.0f;
        for (int i = 1; i < between.corners.Length; ++i)
        {
            betweenMeters += Vector3.Distance(between.corners[i - 1], between.corners[i]);
        }

        if (betweenMeters < spec.PairMinMeters)
        {
            report = failTag + " 601 and 602 are joined directly (" +
                betweenMeters.ToString("0.00", CultureInfo.InvariantCulture) + " m)";
            return false;
        }

        if (!CheckRooms(rooms, startHit.position, spec.CheckStarts, out StringBuilder roomProblems))
        {
            report = failTag + " room check:\n" + roomProblems.ToString() + "\n" + string.Join("\n", audit.ToArray());
            return false;
        }

        ExportRooms(spec, rooms);

        DrawPath(simplified);
        EditorSceneManager.SaveScene(scene, ScenePath);

        StringBuilder text = new StringBuilder();
        text.Append(okTag + " points=");
        text.Append(count.ToString(CultureInfo.InvariantCulture));
        text.Append(" raw=");
        text.Append(path.corners.Length.ToString(CultureInfo.InvariantCulture));
        text.Append(" length_m=");
        text.Append(lengthMeters.ToString("0.00", CultureInfo.InvariantCulture));
        text.Append(" outer_m=");
        text.Append((PX(spec.Bounds.xMax) - PX(spec.Bounds.xMin)).ToString("0.00", CultureInfo.InvariantCulture));
        text.Append("x");
        text.Append((PZ(spec.Bounds.yMin) - PZ(spec.Bounds.yMax)).ToString("0.00", CultureInfo.InvariantCulture));
        text.Append(" rooms=");
        text.Append(rooms.Length.ToString(CultureInfo.InvariantCulture));
        text.Append(" doors=");
        text.Append(doors.ToString(CultureInfo.InvariantCulture));
        text.Append(" pair_m=");
        text.Append(betweenMeters.ToString("0.00", CultureInfo.InvariantCulture));
        for (int i = 0; i < simplified.Length; ++i)
        {
            text.Append("\n  ");
            text.Append(Format(simplified[i]));
        }

        for (int i = 0; i < audit.Count; ++i)
        {
            text.Append("\n  ");
            text.Append(audit[i]);
        }

        report = text.ToString();
        return true;
    }


    internal sealed class FloorGeometry
    {
        public Room[] Rooms;
        public List<Rect> Walkable = new List<Rect>();
        public List<string> Audit = new List<string>();
        public List<DoorSpan> Spans = new List<DoorSpan>();
        public int Doors;
        public List<Landing> Landings = new List<Landing>();
    }

    internal static FloorGeometry BuildGeometry(GameObject root, Shader shader, FloorSpec spec, byte[] mask, int maskWidth)
    {
        FloorY = spec.Y;
        ApplyMaskWindow(spec);
        List<Rect> walkable = new List<Rect>();

        RectInt[] corridors = spec.Corridors;
        for (int i = 0; i < corridors.Length; ++i)
        {
            walkable.Add(AddSlab(root.transform, shader, new Color(236f / 255f, 234f / 255f, 221f / 255f),
                corridors[i], 0.0f, "Corridor", 0, true));
        }

        Room[] rooms = spec.Rooms;
        for (int i = 0; i < rooms.Length; ++i)
        {
            Room room = rooms[i];
            bool navigable = !room.Unreachable && !room.Sealed;
            Rect slab = AddSlab(root.transform, shader, room.Color,
                new RectInt(room.X0, room.Y0, room.X1 - room.X0 + 1, room.Y1 - room.Y0 + 1), 0.0f, room.Name, 0, navigable);
            if (navigable)
            {
                walkable.Add(slab);
            }
        }

        int doors = 0;
        List<string> audit = new List<string>();
        List<DoorSpan> spans = new List<DoorSpan>();
        HashSet<string> bridges = new HashSet<string>();
        List<RectInt> neighbors = new List<RectInt>(corridors);
        for (int i = 0; i < rooms.Length; ++i)
        {
            neighbors.Add(new RectInt(rooms[i].X0, rooms[i].Y0, rooms[i].X1 - rooms[i].X0 + 1, rooms[i].Y1 - rooms[i].Y0 + 1));
        }

        for (int i = 0; i < rooms.Length; ++i)
        {
            // 不可达楼梯房不扫门：它不该有任何出入口。
            if (rooms[i].Unreachable)
            {
                continue;
            }

            RectInt own = new RectInt(rooms[i].X0, rooms[i].Y0, rooms[i].X1 - rooms[i].X0 + 1, rooms[i].Y1 - rooms[i].Y0 + 1);
            for (int n = 0; n < neighbors.Count; ++n)
            {
                if (neighbors[n] == own)
                {
                    continue;
                }

                // 邻居是不可达楼梯房时也不扫门，否则会在别的房间墙上开出通向它的门洞。
                if (n >= corridors.Length && rooms[n - corridors.Length].Unreachable)
                {
                    continue;
                }

                doors += AddDoors(root.transform, shader, mask, maskWidth, rooms[i], neighbors[n], walkable, audit, spans, bridges, n >= corridors.Length);
            }
        }

        for (int i = 0; i < rooms.Length; ++i)
        {
            if (!rooms[i].ForceDoor)
            {
                continue;
            }

            bool hasDoor = false;
            for (int s = 0; s < spans.Count; ++s)
            {
                if (spans[s].Room == rooms[i].Name)
                {
                    hasDoor = true;
                    break;
                }
            }

            if (hasDoor)
            {
                continue;
            }

            int cx = (rooms[i].X0 + rooms[i].X1) / 2;
            int first = cx - 5;
            int last = cx + 5;
            int y0 = rooms[i].Y1 + 1;
            int y1 = y0 + 40;
            for (int c = 0; c < spec.Corridors.Length; ++c)
            {
                if (spec.Corridors[c].yMin > y0 && spec.Corridors[c].yMin < y1)
                {
                    y1 = spec.Corridors[c].yMin;
                }
            }
            if (y1 > spec.Bounds.yMax)
            {
                y1 = spec.Bounds.yMax;
            }
            RectInt bridge = new RectInt(first, y0, last - first + 1, y1 - y0 + 1);
            walkable.Add(AddSlab(root.transform, shader, new Color(236f / 255f, 234f / 255f, 221f / 255f),
                bridge, DoorGrow, "Door", 0, true));
            spans.Add(new DoorSpan { Room = rooms[i].Name, Side = 1, First = first, Last = last, Bridge = bridge });
            audit.Add(rooms[i].Name + " door x " + first + "-" + last + " (forced)");
            ++doors;
        }


        FloorGeometry geo = new FloorGeometry();
        geo.Rooms = rooms;
        geo.Walkable = walkable;
        geo.Audit = audit;
        geo.Spans = spans;
        geo.Doors = doors;
        BuildElevatorShafts(root, shader, spec);
        BuildOutdoorStairs(root, shader, spec);
        geo.Landings = BuildLandings(root, spec, rooms, spans, walkable);
        return geo;
    }

    // 导视图里电梯井是一块深灰实体。这里按同样的读法补一个纯视觉的井道体块：
    // 不参与烘焙、不带碰撞体，只作为楼层上的地标，避免影响已经验收过的寻路。
    static void BuildElevatorShafts(GameObject root, Shader shader, FloorSpec spec)
    {
        Material shaftMaterial = new Material(shader);
        shaftMaterial.color = new Color(0.24f, 0.24f, 0.26f);
        // 井道在导视图上本来就是一块深灰实体，直接按图纸矩形落位，不做任何额外偏移。
        const float HeightMeters = 4.6f;

        for (int i = 0; i < spec.ElevatorShafts.Length; ++i)
        {
            RectInt rect = spec.ElevatorShafts[i];
            float widthMeters = rect.width * Scale;
            float depthMeters = rect.height * Scale;
            float cx = PX(rect.xMin) + widthMeters * 0.5f;
            float cz = PZ(rect.yMax) + depthMeters * 0.5f;
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shaft.name = "ElevatorShaft" + (i + 1).ToString(CultureInfo.InvariantCulture);
            shaft.transform.SetParent(root.transform, false);
            shaft.transform.position = new Vector3(cx, FloorY + HeightMeters * 0.5f, cz);
            shaft.transform.localScale = new Vector3(widthMeters, HeightMeters, depthMeters);
            shaft.GetComponent<Renderer>().sharedMaterial = shaftMaterial;
            Object.DestroyImmediate(shaft.GetComponent<Collider>());
        }
    }

    // 室外楼梯：在米色连廊浅色虚线穿过处铺设纯视觉台阶条块，不加碰撞体以免切断连廊 NavMesh。
    static void BuildOutdoorStairs(GameObject root, Shader shader, FloorSpec spec)
    {
        if (spec.OutdoorStairs == null || spec.OutdoorStairs.Length == 0)
        {
            return;
        }

        Material stairMaterial = new Material(shader);
        stairMaterial.color = new Color(0.64f, 0.61f, 0.54f);
        const float HeightMeters = 0.022f;

        for (int i = 0; i < spec.OutdoorStairs.Length; ++i)
        {
            RectInt rect = spec.OutdoorStairs[i];
            float widthMeters = rect.width * Scale;
            float depthMeters = rect.height * Scale;
            float cx = PX(rect.xMin) + widthMeters * 0.5f;
            float cz = PZ(rect.yMax) + depthMeters * 0.5f;
            GameObject stair = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stair.name = "OutdoorStair" + (i + 1).ToString(CultureInfo.InvariantCulture);
            stair.transform.SetParent(root.transform, false);
            stair.transform.position = new Vector3(cx, FloorY + HeightMeters * 0.5f, cz);
            stair.transform.localScale = new Vector3(widthMeters, HeightMeters, depthMeters);
            stair.GetComponent<Renderer>().sharedMaterial = stairMaterial;
            Object.DestroyImmediate(stair.GetComponent<Collider>());
        }
    }

    static List<Landing> BuildLandings(GameObject root, FloorSpec spec, Room[] rooms, List<DoorSpan> spans,
        List<Rect> walkable)
    {
        List<Landing> landings = new List<Landing>();
        int floorNumber = int.Parse(spec.Name, CultureInfo.InvariantCulture);
        for (int i = 0; i < rooms.Length; ++i)
        {
            if (!rooms[i].Stair || rooms[i].Unreachable)
            {
                continue;
            }

            // 落点取该楼梯房最宽门洞的桥面中心。
            // 注：实测每层每个楼梯房都只有 1 个合格门洞，所以「最宽」与「最窄」等价，
            // 改判据不会移动任何落点（2026-12-07 重烤 46 个落点坐标零变化，已验证）。
            // 一对楼梯组（7F 宽 106 px / 8F 窄 21 px）落点相距 10.73 m 是真实水平跑长，
            // 不是本函数的 bug，见 ADR-0005 的附图与待定项。
            int bestWidth = 0;
            RectInt bestBridge = new RectInt();
            for (int s = 0; s < spans.Count; ++s)
            {
                if (spans[s].Room != rooms[i].Name)
                {
                    continue;
                }

                int width = spans[s].Last - spans[s].First + 1;
                if (width > bestWidth)
                {
                    bestWidth = width;
                    bestBridge = spans[s].Bridge;
                }
            }

            Vector3 spot;
            if (bestWidth > 0)
            {
                spot = new Vector3(PX(bestBridge.x + bestBridge.width * 0.5f), FloorY,
                    PZ(bestBridge.y + bestBridge.height * 0.5f));
            }
            else if (!NearestWalkable(walkable, PX((rooms[i].X0 + rooms[i].X1 + 1) * 0.5f),
                PZ((rooms[i].Y0 + rooms[i].Y1 + 1) * 0.5f), out spot))
            {
                continue;
            }

            landings.Add(new Landing
            {
                Key = StripFloorSuffix(rooms[i].Name),
                Kind = 0,
                Floor = floorNumber,
                Position = spot,
            });
        }

        if (spec.ExtraStairs != null)
        {
            for (int i = 0; i < spec.ExtraStairs.Length; ++i)
            {
                ExtraStairLanding extra = spec.ExtraStairs[i];
                landings.Add(new Landing
                {
                    Key = extra.Key,
                    Kind = 0,
                    Floor = floorNumber,
                    Position = new Vector3(PX(extra.Point.x + 0.5f), FloorY, PZ(extra.Point.y + 0.5f)),
                });
            }
        }

        for (int i = 0; i < spec.Elevators.Length; ++i)
        {
            Vector2Int point = spec.Elevators[i];
            landings.Add(new Landing
            {
                Key = "Elevator" + (i + 1).ToString(CultureInfo.InvariantCulture),
                Kind = 1,
                Floor = floorNumber,
                Position = new Vector3(PX(point.x + 0.5f), FloorY, PZ(point.y + 0.5f)),
            });
        }

        for (int i = 0; i < landings.Count; ++i)
        {
            GameObject marker = new GameObject("Landing_" + landings[i].Key + "_F" + spec.Name);
            marker.transform.SetParent(root.transform, false);
            marker.transform.position = landings[i].Position;
            Debug.Log("landing " + marker.name + " at " + landings[i].Position.ToString("0.00"));
        }

        return landings;
    }

    static bool NearestWalkable(List<Rect> walkable, float x, float z, out Vector3 spot)
    {
        spot = Vector3.zero;
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < walkable.Count; ++i)
        {
            Rect rect = walkable[i];
            float cx = Mathf.Clamp(x, rect.xMin + 0.2f, rect.xMax - 0.2f);
            float cz = Mathf.Clamp(z, rect.yMin + 0.2f, rect.yMax - 0.2f);
            float distance = (cx - x) * (cx - x) + (cz - z) * (cz - z);
            if (distance < best)
            {
                best = distance;
                spot = new Vector3(cx, FloorY, cz);
                found = true;
            }
        }

        return found;
    }

    static string StripFloorSuffix(string name)
    {
        int end = name.Length;
        while (end > 0 && name[end - 1] >= '0' && name[end - 1] <= '9')
        {
            --end;
        }

        return end == name.Length ? name : name.Substring(0, end);
    }

    // 读 Assets/Resources 下的墙线表：每行 "x,y,w,h"，# 开头是注释。
    // 这些矩形是从图纸的深色墙线自动提取的，直接照抄图纸，连门洞一起保留。
    static RectInt[] LoadWallTable(string name)
    {
        string path = Path.Combine(Application.dataPath, "Resources/" + name + ".txt");
        if (!File.Exists(path))
        {
            Debug.LogWarning("wall table not found: " + path);
            return new RectInt[0];
        }

        List<RectInt> list = new List<RectInt>();
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; ++i)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split(',');
            if (parts.Length != 4)
            {
                continue;
            }

            int x;
            int y;
            int w;
            int h;
            if (int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y) &&
                int.TryParse(parts[2], out w) && int.TryParse(parts[3], out h))
            {
                list.Add(new RectInt(x, y, w, h));
            }
        }

        return list.ToArray();
    }

    internal static void BuildWalls(Transform parent, Material wallMaterial, FloorSpec spec, FloorGeometry geo)
    {
        if (!spec.SkipRoomWalls)
        {
            BuildRoomWalls(parent, wallMaterial, geo.Rooms, geo.Spans);
        }

        // 房间边界墙带先建：沿房间矩形从图纸上描出来的墙带命中率最高，
        // 墙线表里与它重合的条目随后跳过，避免同一道墙建两遍。
        List<RectInt> roomWalls = new List<RectInt>();
        if (!string.IsNullOrEmpty(spec.RoomWallTable))
        {
            RectInt[] roomTable = LoadWallTable(spec.RoomWallTable);
            for (int i = 0; i < roomTable.Length; ++i)
            {
                RectInt w = roomTable[i];
                AddWallBox(parent, wallMaterial, w.xMin, w.xMax, w.yMin, w.yMax);
                roomWalls.Add(w);
            }

            Debug.Log("room wall table " + spec.RoomWallTable + ": built " + roomWalls.Count + " pieces");
        }

        if (!string.IsNullOrEmpty(spec.WallTable))
        {
            RectInt[] table = LoadWallTable(spec.WallTable);
            int kept = 0;
            int offSlab = 0;
            int glyph = 0;
            int covered = 0;
            for (int i = 0; i < table.Length; ++i)
            {
                RectInt w = table[i];
                if (roomWalls.Count > 0 && NearAny(roomWalls, w, 3))
                {
                    ++covered;
                    continue;
                }

                if (!OnFloorFootprint(geo.Walkable, w))
                {
                    ++offSlab;
                    continue;
                }

                if (IsGlyphStroke(geo.Rooms, w))
                {
                    ++glyph;
                    continue;
                }

                AddWallBox(parent, wallMaterial, w.xMin, w.xMax, w.yMin, w.yMax);
                ++kept;
            }

            Debug.Log("wall table " + spec.WallTable + ": kept " + kept + " / " + table.Length +
                      " (" + covered + " already built by room wall table, " +
                      offSlab + " off-slab: legend/compass/title/labels, " +
                      glyph + " glyph strokes: room numbers)");
        }

        AddInnerWalls(parent, wallMaterial, spec.ExtraWalls);

        float outerHeight = spec.OuterWallHeight > 0f ? spec.OuterWallHeight : 2.5f;
        AddOuterWalls(parent, wallMaterial, spec.OuterWalls, outerHeight);
    }

    // 两矩形各自外扩 tol 后是否相交：判断墙线表条目是否已被房间边界墙带覆盖。
    static bool NearAny(List<RectInt> boxes, RectInt w, int tol)
    {
        for (int i = 0; i < boxes.Count; ++i)
        {
            RectInt b = boxes[i];
            if (w.xMin <= b.xMax + tol && w.xMax >= b.xMin - tol &&
                w.yMin <= b.yMax + tol && w.yMax >= b.yMin - tol)
            {
                return true;
            }
        }

        return false;
    }

    // 墙表是从图纸的深色笔画自动提取的，图例、指北针、标题、图书馆标签和那条灰色大圆弧
    // 也会被当成墙线。真实墙体一定压在可走楼板上（走廊 + 房间），注记则落在楼板外，
    // 所以只建「中心点落在楼板外扩 3 px 内」的条目。3 px 覆盖墙厚（2-4 px），塔楼墙体一条不丢。
    static bool OnFloorFootprint(List<Rect> walkable, RectInt w)
    {
        float margin = 3f * Scale;
        float cx = PX(w.xMin + w.width * 0.5f);
        float cz = PZ(w.yMin + w.height * 0.5f);
        for (int i = 0; i < walkable.Count; ++i)
        {
            Rect r = walkable[i];
            if (cx >= r.xMin - margin && cx <= r.xMax + margin &&
                cz >= r.yMin - margin && cz <= r.yMax + margin)
            {
                return true;
            }
        }

        return false;
    }

    // 房号数字也是图纸上的深色笔画，会以 1x13 px 这种薄片立在房间里（"135" 的三个数字就是
    // 791,187,1,13 + 810,187,7,1 + 787,187,6,1）。真实隔断都 >= 30 px，所以
    // 「完全落在某房间矩形内缩 2 px 内、且最长边 <= 20 px」的条目一律不建。
    static bool IsGlyphStroke(Room[] rooms, RectInt w)
    {
        if (Mathf.Max(w.width, w.height) > 20)
        {
            return false;
        }

        for (int i = 0; i < rooms.Length; ++i)
        {
            Room r = rooms[i];
            if (w.xMin >= r.X0 + 2 && w.xMax <= r.X1 - 1 &&
                w.yMin >= r.Y0 + 2 && w.yMax <= r.Y1 - 1)
            {
                return true;
            }
        }

        return false;
    }

    static void ExportRooms(FloorSpec spec, Room[] rooms)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        StringBuilder sb = new StringBuilder();
        int exported = 0;
        for (int i = 0; i < rooms.Length; ++i)
        {
            Room room = rooms[i];
            if (room.Stair || room.Sealed)
            {
                continue;
            }

            float x = PX((room.X0 + room.X1 + 1) * 0.5f);
            float z = PZ((room.Y0 + room.Y1 + 1) * 0.5f);
            sb.Append(DisplayName(room.Name, spec.Name));
            sb.Append(",");
            sb.Append(x.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",");
            sb.Append(z.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append("\n");
            ++exported;
        }

        string path = "Assets/Resources/Floor" + spec.Name + "Rooms.txt";
        File.WriteAllText(path, sb.ToString());
        AssetDatabase.Refresh();
        Debug.Log("exported " + exported.ToString(CultureInfo.InvariantCulture) + " rooms to " + path);
    }

    // Strips the per-floor suffix so the demo list reads "717" instead of "Room7177"
    // and "RestroomSouth" instead of "RestroomSouth7". A trailing digit is only dropped
    // when it is the floor marker, never when it is part of the room number itself.
    static string DisplayName(string name, string floor)
    {
        if (name.StartsWith("Room"))
        {
            name = name.Substring(4);
        }

        if (name.Length > floor.Length + 2 && name.EndsWith(floor))
        {
            char before = name[name.Length - floor.Length - 1];
            if (before < '0' || before > '9')
            {
                name = name.Substring(0, name.Length - floor.Length);
            }
        }

        return name;
    }

    static bool CheckRooms(Room[] rooms, Vector3 corridor, Vector2Int[] extraStarts, out StringBuilder problems)
    {
        problems = new StringBuilder();
        NavMeshPath probe = new NavMeshPath();
        List<Vector3> starts = new List<Vector3> { corridor };
        if (extraStarts != null)
        {
            for (int i = 0; i < extraStarts.Length; ++i)
            {
                Vector3 spot = new Vector3(PX(extraStarts[i].x + 0.5f), FloorY + 0.2f, PZ(extraStarts[i].y + 0.5f));
                if (NavMesh.SamplePosition(spot, out NavMeshHit extraHit, 2.0f, NavMesh.AllAreas))
                {
                    starts.Add(extraHit.position);
                }
            }
        }
        for (int i = 0; i < rooms.Length; ++i)
        {
            Room room = rooms[i];
            if (room.Stair || room.Sealed)
            {
                continue;
            }

            Vector3 center = new Vector3(
                PX((room.X0 + room.X1 + 1) * 0.5f),
                FloorY + 0.2f,
                PZ((room.Y0 + room.Y1 + 1) * 0.5f));
            if (!NavMesh.SamplePosition(center, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            {
                problems.Append("\n  ");
                problems.Append(room.Name);
                problems.Append(" has no NavMesh");
                continue;
            }

            bool reachable = false;
            for (int s = 0; s < starts.Count && !reachable; ++s)
            {
                reachable = NavMesh.CalculatePath(starts[s], hit.position, NavMesh.AllAreas, probe) &&
                    probe.status == NavMeshPathStatus.PathComplete;
            }
            if (!reachable)
            {
                problems.Append("\n  ");
                problems.Append(room.Name);
                problems.Append(" not reachable");
            }
        }

        return problems.Length == 0;
    }

    static int AddDoors(Transform parent, Shader shader, byte[] mask, int maskWidth, Room room, RectInt corridor, List<Rect> walkable, List<string> audit, List<DoorSpan> spans, HashSet<string> bridges, bool requireWall)
    {
        int made = 0;
        if (corridor.yMin - room.Y1 > 0 && corridor.yMin - room.Y1 <= MaxNeighborGapPixels)
        {
            int end = corridor.yMin - 1;
            made += ScanSpan(parent, shader, mask, maskWidth, true, room.Y1 + 1, end,
                Mathf.Max(room.X0, corridor.xMin), Mathf.Min(room.X1, corridor.xMax), end, room.Y1 + 1,
                walkable, room.Name, audit, 1, spans, bridges, requireWall);
        }
        else if (room.Y0 - corridor.yMax > 0 && room.Y0 - corridor.yMax <= MaxNeighborGapPixels)
        {
            int begin = corridor.yMax;
            made += ScanSpan(parent, shader, mask, maskWidth, true, begin, room.Y0 - 1,
                Mathf.Max(room.X0, corridor.xMin), Mathf.Min(room.X1, corridor.xMax), room.Y0 - 1, begin,
                walkable, room.Name, audit, 0, spans, bridges, requireWall);
        }
        else if (corridor.xMin - room.X1 > 0 && corridor.xMin - room.X1 <= MaxNeighborGapPixels)
        {
            int end = corridor.xMin - 1;
            made += ScanSpan(parent, shader, mask, maskWidth, false, room.X1 + 1, end,
                Mathf.Max(room.Y0, corridor.yMin), Mathf.Min(room.Y1, corridor.yMax), end, room.X1 + 1,
                walkable, room.Name, audit, 2, spans, bridges, requireWall);
        }
        else if (room.X0 - corridor.xMax > 0 && room.X0 - corridor.xMax <= MaxNeighborGapPixels)
        {
            int begin = corridor.xMax;
            made += ScanSpan(parent, shader, mask, maskWidth, false, begin, room.X0 - 1,
                Mathf.Max(room.Y0, corridor.yMin), Mathf.Min(room.Y1, corridor.yMax), room.X0 - 1, begin,
                walkable, room.Name, audit, 3, spans, bridges, requireWall);
        }

        return made;
    }

    static int ScanSpan(Transform parent, Shader shader, byte[] mask, int maskWidth, bool horizontal,
        int stripeStart, int stripeEnd, int spanStart, int spanEnd, int edgeA, int edgeB, List<Rect> walkable,
        string roomName, List<string> audit, int side, List<DoorSpan> spans, HashSet<string> bridges, bool requireWall)
    {
        int made = 0;
        if (spanEnd < spanStart)
        {
            return 0;
        }

        if (requireWall)
        {
            bool hasWall = false;
            for (int probe = spanStart; probe <= spanEnd && !hasWall; ++probe)
            {
                hasWall = IsBlocked(mask, maskWidth, horizontal, stripeStart, stripeEnd, probe);
            }

            if (!hasWall)
            {
                return 0;
            }
        }

        List<int[]> gaps = new List<int[]>();
        int t = spanStart;
        while (t <= spanEnd)
        {
            if (IsBlocked(mask, maskWidth, horizontal, stripeStart, stripeEnd, t))
            {
                ++t;
                continue;
            }

            int end = t;
            while (end + 1 <= spanEnd && !IsBlocked(mask, maskWidth, horizontal, stripeStart, stripeEnd, end + 1))
            {
                ++end;
            }

            gaps.Add(new int[] { t, end });
            t = end + 1;
        }

        List<int[]> merged = new List<int[]>();
        for (int g = 0; g < gaps.Count; ++g)
        {
            if (merged.Count > 0 && gaps[g][0] - merged[merged.Count - 1][1] - 1 < MergeGapPixels)
            {
                merged[merged.Count - 1][1] = gaps[g][1];
            }
            else
            {
                merged.Add(new int[] { gaps[g][0], gaps[g][1] });
            }
        }

        for (int g = 0; g < merged.Count; ++g)
        {
            int first = merged[g][0];
            int last = merged[g][1];
            if (last - first + 1 < MinDoorPixels)
            {
                continue;
            }

            if (requireWall && last - first + 1 > MaxDoorPixels)
            {
                continue;
            }

            while (last - first + 1 < MinDoorWidth)
            {
                if (first > spanStart)
                {
                    --first;
                }
                else if (last < spanEnd)
                {
                    ++last;
                }
                else
                {
                    break;
                }
            }

            RectInt bridge = horizontal
                ? new RectInt(first, Mathf.Min(edgeA, edgeB), last - first + 1, Mathf.Abs(edgeA - edgeB) + 1)
                : new RectInt(Mathf.Min(edgeA, edgeB), first, Mathf.Abs(edgeA - edgeB) + 1, last - first + 1);
            string key = bridge.x + "," + bridge.y + "," + bridge.width + "," + bridge.height;
            if (bridges.Add(key))
            {
                walkable.Add(AddSlab(parent, shader, new Color(236f / 255f, 234f / 255f, 221f / 255f),
                    bridge, DoorGrow, "Door", 0, true));
            }

            audit.Add(roomName + " door " + (horizontal ? "x" : "y") + " " + first + "-" + last +
                " (" + ((last - first + 1) * Scale).ToString("0.00", CultureInfo.InvariantCulture) + " m)");
            spans.Add(new DoorSpan { Room = roomName, Side = side, First = first, Last = last, Bridge = bridge });
            ++made;
        }

        return made;
    }

    static bool IsBlocked(byte[] mask, int maskWidth, bool horizontal, int stripeStart, int stripeEnd, int t)
    {
        for (int s = stripeStart; s <= stripeEnd; ++s)
        {
            int index = horizontal
                ? (s - MaskY0) * maskWidth + (t - MaskX0)
                : (t - MaskY0) * maskWidth + (s - MaskX0);
            if (mask[index] != 0)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool LoadMask(FloorSpec spec, out byte[] mask, out int maskWidth, out string error)
    {
        ApplyMaskWindow(spec);
        return LoadMask(spec.ImageHint, out mask, out maskWidth, out error);
    }

    internal static bool LoadMask(string imageHint, out byte[] mask, out int maskWidth, out string error)
    {
        mask = null;
        maskWidth = MaskX1 - MaskX0 + 1;
        error = string.Empty;

        string root = Directory.GetParent(Application.dataPath).FullName;
        string docs = Path.Combine(root, "Docs");
        string plan = null;
        if (Directory.Exists(docs))
        {
            string[] files = Directory.GetFiles(docs, "*.png");
            for (int i = 0; i < files.Length; ++i)
            {
                if (files[i].Contains(imageHint))
                {
                    plan = files[i];
                    break;
                }
            }
        }

        if (plan == null)
        {
            error = "Docs/ " + imageHint + ".png not found";
            return false;
        }

        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(plan)))
        {
            Object.DestroyImmediate(texture);
            error = "could not read " + Path.GetFileName(plan);
            return false;
        }

        int tw = texture.width;
        int th = texture.height;
        if (tw <= MaskX1 || th <= MaskY1)
        {
            Object.DestroyImmediate(texture);
            error = "drawing is smaller than the mask window";
            return false;
        }

        Color32[] pixels = texture.GetPixels32();
        Object.DestroyImmediate(texture);

        int height = MaskY1 - MaskY0 + 1;
        mask = new byte[maskWidth * height];
        for (int y = 0; y < height; ++y)
        {
            int row = MaskY0 + y;
            for (int x = 0; x < maskWidth; ++x)
            {
                int col = MaskX0 + x;
                Color32 c = pixels[(th - 1 - row) * tw + col];
                if (c.r < 110 && c.g < 110 && c.b < 110 &&
                    Mathf.Abs(c.r - c.g) < 35 && Mathf.Abs(c.g - c.b) < 35)
                {
                    mask[y * maskWidth + x] = 1;
                }
            }
        }

        return true;
    }

    // 东侧核心筒在图纸上是四面实心的封闭块，门洞扫描永远扫不出开口，楼梯落点被埋在梯井中央。
    // 现场这里有一道通往东侧走道的防火门，方向图没画出来；这里在掩膜副本上把它打开，
    // 让常规的门扫描把这道门连同墙缝一起生成。
    internal static void PunchServiceDoors(byte[] mask, int maskWidth, FloorSpec spec)
    {
        int left;
        int right;
        if (spec.Name == "8")
        {
            // 8F 整层西移 3 px，核心筒东墙落在 x1196-1198。
            left = 1193;
            right = 1200;
        }
        else if (spec.Name == "7" || spec.Name == "6")
        {
            // 6F/7F 核心筒东墙在 x1198-1203 一带，两侧多抹几列避免墙线残留。
            left = 1196;
            right = 1203;
        }
        else if (spec.Name == "5")
        {
            // 5F 北塔这两间在图上都没有画门（一间是竖廊旁的壁龛，一间是东南角的封闭房间），
            // 自己的房墙会把它们砌死，只能先把掩膜上的墙抹开一段。
            left = 1202;
            right = 1203;
        }
        else if (spec.Name == "4")
        {
            // 4F 北塔东核心筒的梯段（x1160-1195 / y421-484）在图上四面实心，
            // 通往东侧竖廊的那道防火门没有画出来，掩膜上先抹开一段。
            left = 1196;
            right = 1200;
        }
        else
        {
            return;
        }

        if (spec.Name == "8")
        {
            // 8F 东南 x1204-1286 那间房在图上四面封死，没有任何门洞；
            // 从北侧走廊 y1268-1287 开一个 2.16 m 的口，否则这间房永远上不了 NavMesh。
            for (int y = 1287; y <= 1290; ++y)
            {
                for (int x = 1240; x <= 1254; ++x)
                {
                    if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                    {
                        continue;
                    }

                    mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
                }
            }

            Debug.Log("south east room opened for floor 8 at x1240-1254 y1287-1290");
        }

        if (spec.Name == "4")
        {
            // 东核心筒梯段朝东开 2.88 m，接到北塔东侧竖廊。
            for (int y = 440; y <= 460; ++y)
            {
                for (int x = 1196; x <= 1200; ++x)
                {
                    if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                    {
                        continue;
                    }

                    mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
                }
            }

            Debug.Log("4F east core stair door opened at x1196-1200 y440-460");
        }

        if (spec.Name == "5")
        {
            // 壁龛朝东开 1.87 m。
            for (int y = 548; y <= 560; ++y)
            {
                for (int x = 1202; x <= 1203; ++x)
                {
                    if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                    {
                        continue;
                    }

                    mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
                }
            }

            // 北塔东南角那间朝北开 2.16 m。
            for (int y = 608; y <= 611; ++y)
            {
                for (int x = 1215; x <= 1229; ++x)
                {
                    if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                    {
                        continue;
                    }

                    mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
                }
            }

            // 东核心筒的梯段在图上四面实心，通往东侧竖廊的防火门没有画出来，
            // 不抹开的话 StairsEastCoreA5 永远生不出门洞与落点。
            for (int y = 435; y <= 455; ++y)
            {
                for (int x = 1199; x <= 1203; ++x)
                {
                    if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                    {
                        continue;
                    }

                    mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
                }
            }

            Debug.Log("5F north tower nooks opened at x1202-1203/y548-560 and x1215-1229/y608-611");
            Debug.Log("5F east core stair door opened at x1199-1203 y435-455");
        }

        for (int y = ServiceDoorY0; y <= ServiceDoorY1; ++y)
        {
            for (int x = left; x <= right; ++x)
            {
                if (x < MaskX0 || x > MaskX1 || y < MaskY0 || y > MaskY1)
                {
                    continue;
                }

                mask[(y - MaskY0) * maskWidth + (x - MaskX0)] = 0;
            }
        }

        Debug.Log("service door punched for floor " + spec.Name + " at x" + left + "-" + right +
            " y" + ServiceDoorY0 + "-" + ServiceDoorY1);
    }

    static Rect AddSlab(Transform parent, Shader shader, Color color, RectInt pixels, float grow, string name, int area, bool navigable)
    {
        float x0 = PX(pixels.xMin) - grow;
        float x1 = PX(pixels.xMax) + grow;
        float z1 = PZ(pixels.yMin) + grow;
        float z0 = PZ(pixels.yMax) - grow;

        // 严格分层高差彻底消除不同楼板与重叠走廊之间的 Z-fighting：
        // Door(-4mm) < Corridor(0..+1.2mm) < Room/Restroom(+6mm) < Stairs(+14mm) < OutdoorStair(+22mm)
        float yLift = 0.006f;
        if (string.Equals(name, "Door", System.StringComparison.OrdinalIgnoreCase))
        {
            yLift = -0.004f;
        }
        else if (string.Equals(name, "Corridor", System.StringComparison.OrdinalIgnoreCase))
        {
            yLift = (x1 - x0 >= z1 - z0) ? 0.0f : 0.0012f;
        }
        else if (name.StartsWith("Stair", System.StringComparison.OrdinalIgnoreCase))
        {
            yLift = 0.014f;
        }

        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.position = new Vector3((x0 + x1) * 0.5f, FloorY - 0.1f + yLift, (z0 + z1) * 0.5f);
        box.transform.localScale = new Vector3(x1 - x0, 0.2f, z1 - z0);
        Material material = new Material(shader);
        material.color = color;
        box.GetComponent<Renderer>().sharedMaterial = material;
        if (navigable)
        {
            GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.NavigationStatic);
            GameObjectUtility.SetNavMeshArea(box, area);
        }

        return Rect.MinMaxRect(x0, z0, x1, z1);
    }

    static void BuildRoomWalls(Transform parent, Material material, Room[] rooms, List<DoorSpan> spans)
{
    const int Thickness = 2;
    for (int i = 0; i < rooms.Length; ++i)
    {
        Room room = rooms[i];
        if (room.NoWalls)
        {
            continue;
        }

        for (int side = 0; side < 4; ++side)
        {
            int first = side < 2 ? room.X0 : room.Y0;
            int last = side < 2 ? room.X1 : room.Y1;
            List<int[]> gaps = new List<int[]>();
            for (int s = 0; s < spans.Count; ++s)
            {
                if (spans[s].Room == room.Name && spans[s].Side == side)
                {
                    gaps.Add(new int[] { spans[s].First, spans[s].Last });
                }
            }

            gaps.Sort((a, b) => a[0].CompareTo(b[0]));
            int cursor = first;
            for (int g = 0; g < gaps.Count; ++g)
            {
                if (gaps[g][0] > cursor)
                {
                    AddWallSegment(parent, material, room, side, cursor, gaps[g][0] - 1, Thickness);
                }

                if (gaps[g][1] + 1 > cursor)
                {
                    cursor = gaps[g][1] + 1;
                }
            }

            if (cursor <= last)
            {
                AddWallSegment(parent, material, room, side, cursor, last, Thickness);
            }
        }
    }
}

static void AddWallSegment(Transform parent, Material material, Room room, int side, int a, int b, int thickness)
{
    float x0;
    float x1;
    float z0;
    float z1;
    if (side == 0)
    {
        x0 = PX(a);
        x1 = PX(b + 1);
        z1 = PZ(room.Y0);
        z0 = PZ(room.Y0 - thickness);
    }
    else if (side == 1)
    {
        x0 = PX(a);
        x1 = PX(b + 1);
        z1 = PZ(room.Y1 + 1 + thickness);
        z0 = PZ(room.Y1 + 1);
    }
    else if (side == 2)
    {
        x0 = PX(room.X1 + 1);
        x1 = PX(room.X1 + 1 + thickness);
        z1 = PZ(a);
        z0 = PZ(b + 1);
    }
    else
    {
        x0 = PX(room.X0 - thickness);
        x1 = PX(room.X0);
        z1 = PZ(a);
        z0 = PZ(b + 1);
    }

    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
    box.name = "Wall";
    box.transform.SetParent(parent, false);
    box.transform.position = new Vector3((x0 + x1) * 0.5f, FloorY + 1.25f, (z0 + z1) * 0.5f);
    box.transform.localScale = new Vector3(x1 - x0, 2.5f, z1 - z0);
    box.GetComponent<Renderer>().sharedMaterial = material;
    GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.NavigationStatic);
    GameObjectUtility.SetNavMeshArea(box, 1);
}

static void AddWallBox(Transform parent, Material material, int px0, int px1, int py0, int py1, int orderIndex = 0)
{
    // 二级墙统一标准厚度 0.28 m（约 2 px），保留闭区间长轴 +1 避免相邻段裂隙；
    // 横/竖墙顶面错开 4 mm + 微偏移，彻底消灭转角/T 型接头 Z-fighting。
    const float InnerWallThickness = 0.28f;
    float x0 = PX(px0);
    float x1 = PX(px1 + 1);
    float z1 = PZ(py0);
    float z0 = PZ(py1 + 1);
    float sx = Mathf.Max(0.14f, x1 - x0);
    float sz = Mathf.Max(0.14f, z1 - z0);
    bool horizontal = sx >= sz;
    if (horizontal && sz <= 0.65f && sx >= sz * 1.35f)
    {
        sz = InnerWallThickness;
    }
    else if (!horizontal && sx <= 0.65f && sz >= sx * 1.35f)
    {
        sx = InnerWallThickness;
    }
    if (!horizontal)
    {
        sx = Mathf.Max(0.14f, sx - 0.002f);
    }

    float h = 2.5f + (horizontal ? 0.0f : 0.004f) + (orderIndex % 7) * 0.00025f;
    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
    box.name = "Wall";
    box.transform.SetParent(parent, false);
    box.transform.position = new Vector3((x0 + x1) * 0.5f, FloorY + h * 0.5f, (z0 + z1) * 0.5f);
    box.transform.localScale = new Vector3(sx, h, sz);
    box.GetComponent<Renderer>().sharedMaterial = material;
    GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.NavigationStatic);
    GameObjectUtility.SetNavMeshArea(box, 1);
}

    struct WallBand
    {
        public float X0, X1, Y0, Y1;
        public float Width => X1 - X0;
        public float Height => Y1 - Y0;
    }

    static void AddInnerWalls(Transform parent, Material material, RectInt[] walls)
    {
        if (walls == null || walls.Length == 0) return;

        // 将 5F/6F 等像素分解产生的共线碎墙段与 1x1 碎块合并成一整面笔直连续的二级墙，
        // 再统一标准化为 0.28 m 厚度并错开横/竖高度防 Z-fighting。
        const float InnerWallThickness = 0.28f;
        List<WallBand> merged = MergeCollinearWalls(
            walls, inclusiveEnd: true, maxThickPx: 4.5f, centerTolPx: 2.0f, gapTolPx: 1.5f, maxBandPx: 5.0f);

        for (int i = 0; i < merged.Count; ++i)
        {
            WallBand b = merged[i];
            float x0 = PX(b.X0);
            float x1 = PX(b.X1);
            float z1 = PZ(b.Y0);
            float z0 = PZ(b.Y1);
            float sx = Mathf.Max(0.14f, x1 - x0);
            float sz = Mathf.Max(0.14f, z1 - z0);
            bool horizontal = sx >= sz;
            if (horizontal && sz <= 0.65f && sx >= sz * 1.35f)
            {
                sz = InnerWallThickness;
            }
            else if (!horizontal && sx <= 0.65f && sz >= sx * 1.35f)
            {
                sx = InnerWallThickness;
            }
            if (!horizontal)
            {
                sx = Mathf.Max(0.14f, sx - 0.002f);
            }

            float h = 2.5f + (horizontal ? 0.0f : 0.004f) + (i % 7) * 0.00025f;
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Wall";
            box.transform.SetParent(parent, false);
            box.transform.position = new Vector3((x0 + x1) * 0.5f, FloorY + h * 0.5f, (z0 + z1) * 0.5f);
            box.transform.localScale = new Vector3(sx, h, sz);
            box.GetComponent<Renderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.NavigationStatic);
            GameObjectUtility.SetNavMeshArea(box, 1);
        }
    }

static void AddOuterWalls(Transform parent, Material material, RectInt[] walls, float height)
    {
        if (walls == null || walls.Length == 0) return;

        // 先合并并排扫描线与共线分段外墙，再剔除贴附在粗外墙旁的 1-2 px 锯齿毛刺条，
        // 最后统一一级墙标准厚度 0.78 m（约 5.4 px）并错开横/竖高度防 Z-fighting。
        const float OuterWallThickness = 0.78f;
        List<WallBand> merged = MergeCollinearWalls(
            walls, inclusiveEnd: false, maxThickPx: 9.5f, centerTolPx: 3.5f, gapTolPx: 2.0f, maxBandPx: 10.5f);

        for (int i = 0; i < merged.Count; ++i)
        {
            WallBand b = merged[i];
            float minPx = Mathf.Min(b.Width, b.Height);
            float maxPx = Mathf.Max(b.Width, b.Height);
            if (minPx <= 2.2f && maxPx >= minPx * 2.0f && IsOuterWallFringe(merged, i))
            {
                continue;
            }

            float x0 = PX(b.X0);
            float x1 = PX(b.X1);
            float z1 = PZ(b.Y0);
            float z0 = PZ(b.Y1);
            float sx = Mathf.Max(0.14f, x1 - x0);
            float sz = Mathf.Max(0.14f, z1 - z0);
            bool horizontal = sx >= sz;
            if (minPx >= 3.0f && minPx <= 9.5f && maxPx >= minPx * 1.5f)
            {
                if (horizontal) sz = OuterWallThickness;
                else sx = OuterWallThickness;
            }
            if (!horizontal)
            {
                sx = Mathf.Max(0.14f, sx - 0.002f);
            }

            float h = height + (horizontal ? 0.0f : 0.005f) + (i % 7) * 0.00025f;
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "OuterWall";
            box.transform.SetParent(parent, false);
            box.transform.position = new Vector3((x0 + x1) * 0.5f, FloorY + h * 0.5f, (z0 + z1) * 0.5f);
            box.transform.localScale = new Vector3(sx, h, sz);
            box.GetComponent<Renderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.NavigationStatic);
            GameObjectUtility.SetNavMeshArea(box, 1);
        }
    }

    static List<WallBand> MergeCollinearWalls(
        RectInt[] rects, bool inclusiveEnd, float maxThickPx, float centerTolPx, float gapTolPx, float maxBandPx)
    {
        List<WallBand> segs = new List<WallBand>(rects.Length);
        float endPad = inclusiveEnd ? 1.0f : 0.0f;
        for (int i = 0; i < rects.Length; ++i)
        {
            RectInt r = rects[i];
            segs.Add(new WallBand
            {
                X0 = r.xMin,
                X1 = r.xMax + endPad,
                Y0 = r.yMin,
                Y1 = r.yMax + endPad,
            });
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            int i = 0;
            while (i < segs.Count)
            {
                int oi = ClassifyWallOrient(segs[i], maxThickPx);
                if (oi == 3) { ++i; continue; }

                bool mergedAny = false;
                int j = i + 1;
                while (j < segs.Count)
                {
                    int oj = ClassifyWallOrient(segs[j], maxThickPx);
                    if (oj == 3) { ++j; continue; }

                    WallBand a = segs[i];
                    WallBand b = segs[j];
                    bool canV = (oi == 1 || oi == 2) && (oj == 1 || oj == 2);
                    bool canH = (oi == 0 || oi == 2) && (oj == 0 || oj == 2);
                    bool did = false;

                    float combW = Mathf.Max(a.X1, b.X1) - Mathf.Min(a.X0, b.X0);
                    float combH = Mathf.Max(a.Y1, b.Y1) - Mathf.Min(a.Y0, b.Y0);

                    if (canV && (oi == 1 || oj == 1 || combH > combW))
                    {
                        float cxa = 0.5f * (a.X0 + a.X1);
                        float cxb = 0.5f * (b.X0 + b.X1);
                        float dy = Mathf.Max(b.Y0 - a.Y1, a.Y0 - b.Y1);
                        float ovY = Mathf.Min(a.Y1, b.Y1) - Mathf.Max(a.Y0, b.Y0);
                        if (Mathf.Abs(cxa - cxb) <= centerTolPx && combW <= maxBandPx && dy <= gapTolPx)
                        {
                            float nx0, nx1;
                            if (ovY > 2.0f && combW <= maxThickPx)
                            {
                                nx0 = Mathf.Min(a.X0, b.X0);
                                nx1 = Mathf.Max(a.X1, b.X1);
                            }
                            else
                            {
                                float la = a.Height;
                                float lb = b.Height;
                                float cx = (cxa * la + cxb * lb) / Mathf.Max(la + lb, 1e-4f);
                                float hw = Mathf.Min(maxThickPx, Mathf.Max(a.Width, b.Width)) * 0.5f;
                                nx0 = cx - hw;
                                nx1 = cx + hw;
                            }
                            segs[i] = new WallBand { X0 = nx0, X1 = nx1, Y0 = Mathf.Min(a.Y0, b.Y0), Y1 = Mathf.Max(a.Y1, b.Y1) };
                            segs.RemoveAt(j);
                            oi = ClassifyWallOrient(segs[i], maxThickPx);
                            did = true; changed = true; mergedAny = true;
                        }
                    }

                    if (!did && canH && (oi == 0 || oj == 0 || combW >= combH))
                    {
                        float cya = 0.5f * (a.Y0 + a.Y1);
                        float cyb = 0.5f * (b.Y0 + b.Y1);
                        float dx = Mathf.Max(b.X0 - a.X1, a.X0 - b.X1);
                        float ovX = Mathf.Min(a.X1, b.X1) - Mathf.Max(a.X0, b.X0);
                        if (Mathf.Abs(cya - cyb) <= centerTolPx && combH <= maxBandPx && dx <= gapTolPx)
                        {
                            float ny0, ny1;
                            if (ovX > 2.0f && combH <= maxThickPx)
                            {
                                ny0 = Mathf.Min(a.Y0, b.Y0);
                                ny1 = Mathf.Max(a.Y1, b.Y1);
                            }
                            else
                            {
                                float la = a.Width;
                                float lb = b.Width;
                                float cy = (cya * la + cyb * lb) / Mathf.Max(la + lb, 1e-4f);
                                float hh = Mathf.Min(maxThickPx, Mathf.Max(a.Height, b.Height)) * 0.5f;
                                ny0 = cy - hh;
                                ny1 = cy + hh;
                            }
                            segs[i] = new WallBand { X0 = Mathf.Min(a.X0, b.X0), X1 = Mathf.Max(a.X1, b.X1), Y0 = ny0, Y1 = ny1 };
                            segs.RemoveAt(j);
                            oi = ClassifyWallOrient(segs[i], maxThickPx);
                            did = true; changed = true; mergedAny = true;
                        }
                    }

                    if (!did) ++j;
                }
                if (!mergedAny) ++i;
            }
        }
        return segs;
    }

    // 0 = 水平墙, 1 = 竖直墙, 2 = 小方碎块（可被水平或竖直吸收）, 3 = 大体块（不合并）
    static int ClassifyWallOrient(WallBand b, float maxThickPx)
    {
        if (b.Width <= maxThickPx && b.Height <= maxThickPx) return 2;
        if (b.Width >= b.Height && b.Height <= maxThickPx) return 0;
        if (b.Height >= b.Width && b.Width <= maxThickPx) return 1;
        return 3;
    }

    static bool IsOuterWallFringe(List<WallBand> walls, int index)
    {
        WallBand r = walls[index];
        bool isH = r.Width >= r.Height;
        for (int j = 0; j < walls.Count; ++j)
        {
            if (j == index) continue;
            WallBand o = walls[j];
            if (Mathf.Min(o.Width, o.Height) < 3.0f) continue;
            if (isH)
            {
                if (o.Y0 <= r.Y1 + 1.5f && o.Y1 >= r.Y0 - 1.5f)
                {
                    float ov = Mathf.Min(r.X1, o.X1) - Mathf.Max(r.X0, o.X0);
                    if (ov >= r.Width * 0.5f) return true;
                }
            }
            else
            {
                if (o.X0 <= r.X1 + 1.5f && o.X1 >= r.X0 - 1.5f)
                {
                    float ov = Mathf.Min(r.Y1, o.Y1) - Mathf.Max(r.Y0, o.Y0);
                    if (ov >= r.Height * 0.5f) return true;
                }
            }
        }
        return false;
    }

    internal static float PX(float pixel)
    {
        return (pixel - OriginX) * Scale;
    }

    internal static float PZ(float pixel)
    {
        return (OriginY - pixel) * Scale;
    }

    static bool InsideAny(List<Rect> rects, Vector3 point, float pad)
    {
        for (int i = 0; i < rects.Count; ++i)
        {
            Rect rect = rects[i];
            if (point.x >= rect.xMin - pad && point.x <= rect.xMax + pad &&
                point.z >= rect.yMin - pad && point.z <= rect.yMax + pad)
            {
                return true;
            }
        }

        return false;
    }

    static bool SegmentHitsRect(Vector3 a, Vector3 b, float x0, float x1, float z0, float z1)
    {
        float t0 = 0.0f;
        float t1 = 1.0f;
        if (!Clip(-(b.x - a.x), a.x - x0, ref t0, ref t1)) return false;
        if (!Clip(b.x - a.x, x1 - a.x, ref t0, ref t1)) return false;
        if (!Clip(-(b.z - a.z), a.z - z0, ref t0, ref t1)) return false;
        if (!Clip(b.z - a.z, z1 - a.z, ref t0, ref t1)) return false;
        return true;
    }

    static bool Clip(float p, float q, ref float t0, ref float t1)
    {
        const float Eps = 1e-6f;
        if (p < -Eps)
        {
            float t = q / p;
            if (t > t1) return false;
            if (t > t0) t0 = t;
            return true;
        }

        if (p > Eps)
        {
            float t = q / p;
            if (t < t0) return false;
            if (t < t1) t1 = t;
            return true;
        }

        return q >= 0.0f;
    }

    internal static Camera CreateLookDownCamera(float centerY, float heightAboveCenter)
    {
        return CreateLookDownCameraCore(centerY, heightAboveCenter);
    }

    static void CreateLookDownCamera()
    {
        CreateLookDownCameraCore(FloorY, 80.0f);
    }

    static Camera CreateLookDownCameraCore(float centerY, float heightAboveCenter)
    {
        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 42.0f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.93f, 0.93f, 0.91f);
        camera.nearClipPlane = 0.3f;
        float cx = (PX(816) + PX(1297)) * 0.5f;
        float cz = (PZ(880) + PZ(1363)) * 0.5f;
        cameraObject.transform.position = new Vector3(cx, centerY + heightAboveCenter, cz);
        cameraObject.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
        cameraObject.AddComponent<AudioListener>();
        return camera;
    }

    internal static void CreateLight()
    {
        GameObject lightObject = new GameObject("Directional Light");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        lightObject.transform.rotation = Quaternion.Euler(50.0f, -30.0f, 0.0f);
    }

    static void DrawPath(Vector3[] points)
    {
        GameObject lineObject = new GameObject("PathLine");
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = points.Length;
        Vector3[] raised = new Vector3[points.Length];
        for (int i = 0; i < points.Length; ++i)
        {
            raised[i] = new Vector3(points[i].x, FloorY + 0.05f, points[i].z);
        }

        line.SetPositions(raised);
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

    static string Format(Vector3 point)
    {
        return point.x.ToString("0.000", CultureInfo.InvariantCulture) + " " +
            point.y.ToString("0.000", CultureInfo.InvariantCulture) + " " +
            point.z.ToString("0.000", CultureInfo.InvariantCulture);
    }
}