#include "nav_api.h"

#include <cmath>
#include <utility>
#include <vector>

namespace {

float distance_between(NavVec3 a, NavVec3 b) {
    float dx = b.x - a.x;
    float dy = b.y - a.y;
    float dz = b.z - a.z;
    return std::sqrt(dx * dx + dy * dy + dz * dz);
}

float distance_to_segment(NavVec3 point, NavVec3 a, NavVec3 b) {
    float abx = b.x - a.x;
    float aby = b.y - a.y;
    float abz = b.z - a.z;
    float apx = point.x - a.x;
    float apy = point.y - a.y;
    float apz = point.z - a.z;
    float ab_length_sq = abx * abx + aby * aby + abz * abz;
    float t = 0.0f;
    if (ab_length_sq > 1.0e-8f) {
        t = (apx * abx + apy * aby + apz * abz) / ab_length_sq;
        if (t < 0.0f) {
            t = 0.0f;
        } else if (t > 1.0f) {
            t = 1.0f;
        }
    }
    float dx = apx - abx * t;
    float dy = apy - aby * t;
    float dz = apz - abz * t;
    return std::sqrt(dx * dx + dy * dy + dz * dz);
}

}  // namespace

extern "C" int nav_simplify_path(
    const NavVec3* in_points,
    int in_count,
    NavVec3* out_points,
    int out_capacity,
    float* out_length_m) {
    if (in_points == nullptr || out_points == nullptr || out_length_m == nullptr) {
        return -1;
    }
    if (in_count < 0 || out_capacity < 0) {
        return -1;
    }
    if (in_count == 0) {
        *out_length_m = 0.0f;
        return 0;
    }
    if (in_count == 1) {
        if (out_capacity < 1) {
            return -1;
        }
        out_points[0] = in_points[0];
        *out_length_m = 0.0f;
        return 1;
    }

    const float k_epsilon_m = 0.05f;
    std::vector<char> keep(static_cast<size_t>(in_count), 0);
    keep[0] = 1;
    keep[static_cast<size_t>(in_count - 1)] = 1;
    std::vector<std::pair<int, int>> stack;
    stack.push_back(std::make_pair(0, in_count - 1));
    while (!stack.empty()) {
        std::pair<int, int> range = stack.back();
        stack.pop_back();
        float max_distance = 0.0f;
        int max_index = -1;
        for (int i = range.first + 1; i < range.second; ++i) {
            float distance = distance_to_segment(in_points[i], in_points[range.first], in_points[range.second]);
            if (distance > max_distance) {
                max_distance = distance;
                max_index = i;
            }
        }
        if (max_index >= 0 && max_distance > k_epsilon_m) {
            keep[static_cast<size_t>(max_index)] = 1;
            stack.push_back(std::make_pair(range.first, max_index));
            stack.push_back(std::make_pair(max_index, range.second));
        }
    }

    int count = 0;
    for (int i = 0; i < in_count; ++i) {
        if (keep[static_cast<size_t>(i)]) {
            ++count;
        }
    }
    if (count > out_capacity) {
        return -1;
    }

    int written = 0;
    for (int i = 0; i < in_count; ++i) {
        if (keep[static_cast<size_t>(i)]) {
            out_points[written] = in_points[i];
            ++written;
        }
    }

    float length = 0.0f;
    for (int i = 1; i < written; ++i) {
        length += distance_between(out_points[i - 1], out_points[i]);
    }
    *out_length_m = length;
    return written;
}
