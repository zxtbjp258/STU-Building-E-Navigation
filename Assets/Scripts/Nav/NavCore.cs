using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

public static class NavCore
{
    const string Lib = "navcore";
#if !UNITY_WEBGL || UNITY_EDITOR
    static bool nativeFailed;
#endif

    [StructLayout(LayoutKind.Sequential)]
    struct NavVec3
    {
        public float x;
        public float y;
        public float z;
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr nav_version();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int nav_simplify_path(
        NavVec3[] inPoints,
        int inCount,
        NavVec3[] outPoints,
        int outCapacity,
        out float outLengthM);
#endif

    public static string Version()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (!nativeFailed)
        {
            try
            {
                IntPtr pointer = nav_version();
                return pointer == IntPtr.Zero ? string.Empty : Marshal.PtrToStringAnsi(pointer);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                MarkNativeFallback(ex);
            }
        }
#endif
        return "0.2.0-managed";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NavFloorLink
    {
        public int kind;
        public int fromFloor;
        public int toFloor;
        public float costM;
    }

    public const int LinkStairs = 0;
    public const int LinkElevator = 1;
    public const int PreferAny = -1;

#if !UNITY_WEBGL || UNITY_EDITOR
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int nav_floor_of(float y, float baseY, float storeyHeight);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int nav_plan_route(
        int floorCount,
        NavFloorLink[] links,
        int linkCount,
        int startFloor,
        int endFloor,
        int prefer,
        int[] outLinkIndices,
        int outCapacity,
        out float outCostM);
#endif

    public static int FloorOf(float y, float baseY, float storeyHeight)
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (!nativeFailed)
        {
            try
            {
                return nav_floor_of(y, baseY, storeyHeight);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                MarkNativeFallback(ex);
            }
        }
#endif
        if (!(storeyHeight > 0.0f)) return -1;
        return (int)((y - baseY) / storeyHeight + 0.5f);
    }

    public static int[] PlanRoute(NavFloorLink[] links, int floorCount, int startFloor, int endFloor,
        int prefer, out float costMeters)
    {
        costMeters = 0.0f;
        if (links == null || links.Length == 0 || floorCount <= 0)
        {
            return Array.Empty<int>();
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        if (!nativeFailed)
        {
            try
            {
                int[] indices = new int[links.Length];
                int count = nav_plan_route(floorCount, links, links.Length, startFloor, endFloor, prefer,
                    indices, indices.Length, out costMeters);
                if (count <= 0)
                {
                    return Array.Empty<int>();
                }

                int[] used = new int[count];
                Array.Copy(indices, used, count);
                return used;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                MarkNativeFallback(ex);
            }
        }
#endif

        return PlanRouteManaged(links, floorCount, startFloor, endFloor, prefer, out costMeters);
    }

    public static int SimplifyPath(Vector3[] input, out Vector3[] output, out float lengthMeters)
    {
        output = Array.Empty<Vector3>();
        lengthMeters = 0.0f;
        if (input == null || input.Length == 0)
        {
            return 0;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        if (!nativeFailed)
        {
            try
            {
                NavVec3[] raw = new NavVec3[input.Length];
                for (int i = 0; i < input.Length; ++i)
                {
                    raw[i].x = input[i].x;
                    raw[i].y = input[i].y;
                    raw[i].z = input[i].z;
                }

                NavVec3[] kept = new NavVec3[input.Length];
                int count = nav_simplify_path(raw, raw.Length, kept, kept.Length, out lengthMeters);
                if (count < 0)
                {
                    return count;
                }

                output = new Vector3[count];
                for (int i = 0; i < count; ++i)
                {
                    output[i] = new Vector3(kept[i].x, kept[i].y, kept[i].z);
                }
                return count;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                MarkNativeFallback(ex);
            }
        }
#endif

        return SimplifyPathManaged(input, out output, out lengthMeters);
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    static void MarkNativeFallback(Exception ex)
    {
        if (!nativeFailed)
        {
            nativeFailed = true;
            Debug.LogWarning("NavCore native library unavailable, switching to managed fallback: " + ex.Message);
        }
    }
#endif

    static int[] PlanRouteManaged(NavFloorLink[] links, int floorCount, int startFloor, int endFloor,
        int prefer, out float costMeters)
    {
        costMeters = 0.0f;
        if (startFloor < 0 || startFloor >= floorCount || endFloor < 0 || endFloor >= floorCount) return Array.Empty<int>();
        if (prefer < -1 || prefer > 1 || startFloor == endFloor) return Array.Empty<int>();

        const float unreachable = 1.0e30f;
        float[] bestCost = new float[floorCount];
        int[] cameFrom = new int[floorCount];
        int[] cameLink = new int[floorCount];
        bool[] settled = new bool[floorCount];
        for (int i = 0; i < floorCount; ++i)
        {
            bestCost[i] = unreachable;
            cameFrom[i] = -1;
            cameLink[i] = -1;
        }
        bestCost[startFloor] = 0.0f;

        for (int round = 0; round < floorCount; ++round)
        {
            int current = -1;
            float currentCost = unreachable;
            for (int f = 0; f < floorCount; ++f)
            {
                if (!settled[f] && bestCost[f] < currentCost)
                {
                    currentCost = bestCost[f];
                    current = f;
                }
            }
            if (current < 0) break;
            settled[current] = true;
            if (current == endFloor) break;

            for (int i = 0; i < links.Length; ++i)
            {
                NavFloorLink link = links[i];
                if (prefer >= 0 && link.kind != prefer) continue;
                if (link.fromFloor < 0 || link.fromFloor >= floorCount || link.toFloor < 0 || link.toFloor >= floorCount) continue;
                if (link.costM < 0.0f) continue;

                int other = link.fromFloor == current ? link.toFloor : (link.toFloor == current ? link.fromFloor : -1);
                if (other < 0 || settled[other]) continue;

                float candidate = currentCost + link.costM;
                if (candidate < bestCost[other])
                {
                    bestCost[other] = candidate;
                    cameFrom[other] = current;
                    cameLink[other] = i;
                }
            }
        }

        if (cameLink[endFloor] < 0) return Array.Empty<int>();
        List<int> rev = new List<int>();
        int cursor = endFloor;
        while (cursor != startFloor)
        {
            int linkIdx = cameLink[cursor];
            int prev = cameFrom[cursor];
            if (linkIdx < 0 || prev < 0 || rev.Count > floorCount) return Array.Empty<int>();
            rev.Add(linkIdx);
            cursor = prev;
        }
        rev.Reverse();
        costMeters = bestCost[endFloor];
        return rev.ToArray();
    }

    static int SimplifyPathManaged(Vector3[] input, out Vector3[] output, out float lengthMeters)
    {
        int n = input.Length;
        if (n == 1)
        {
            output = new[] { input[0] };
            lengthMeters = 0.0f;
            return 1;
        }

        const float epsilon = 0.05f;
        bool[] keep = new bool[n];
        keep[0] = true;
        keep[n - 1] = true;
        Stack<(int a, int b)> stack = new Stack<(int, int)>();
        stack.Push((0, n - 1));

        while (stack.Count > 0)
        {
            var range = stack.Pop();
            float maxDist = 0.0f;
            int maxIdx = -1;
            Vector3 pa = input[range.a];
            Vector3 pb = input[range.b];
            Vector3 ab = pb - pa;
            float abLenSq = ab.sqrMagnitude;
            for (int i = range.a + 1; i < range.b; ++i)
            {
                float t = abLenSq > 1.0e-8f ? Mathf.Clamp01(Vector3.Dot(input[i] - pa, ab) / abLenSq) : 0.0f;
                float d = Vector3.Distance(input[i], pa + ab * t);
                if (d > maxDist)
                {
                    maxDist = d;
                    maxIdx = i;
                }
            }
            if (maxIdx >= 0 && maxDist > epsilon)
            {
                keep[maxIdx] = true;
                stack.Push((range.a, maxIdx));
                stack.Push((maxIdx, range.b));
            }
        }

        List<Vector3> pts = new List<Vector3>(n);
        for (int i = 0; i < n; ++i)
        {
            if (keep[i]) pts.Add(input[i]);
        }

        float total = 0.0f;
        for (int i = 1; i < pts.Count; ++i)
        {
            total += Vector3.Distance(pts[i - 1], pts[i]);
        }

        output = pts.ToArray();
        lengthMeters = total;
        return output.Length;
    }
}
