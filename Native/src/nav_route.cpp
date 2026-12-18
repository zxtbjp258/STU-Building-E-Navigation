#include "nav_api.h"

#include <vector>

namespace {

const float k_unreachable = 1.0e30f;

bool link_kind_allowed(int kind, int prefer) {
    if (prefer < 0) {
        return true;
    }
    return kind == prefer;
}

bool floor_in_range(int floor, int floor_count) {
    return floor >= 0 && floor < floor_count;
}

}  // namespace

extern "C" int nav_floor_of(float y, float base_y, float storey_height) {
    if (!(storey_height > 0.0f)) {
        return -1;
    }

    float offset = (y - base_y) / storey_height;
    // The slab sits at the bottom of each storey, so round to the nearest level
    // instead of truncating: y slightly below a slab still belongs to that floor.
    return static_cast<int>(offset + 0.5f);
}

extern "C" int nav_plan_route(
    int floor_count,
    const NavFloorLink* links,
    int link_count,
    int start_floor,
    int end_floor,
    int prefer,
    int* out_link_indices,
    int out_capacity,
    float* out_cost_m) {
    if (out_cost_m != nullptr) {
        *out_cost_m = 0.0f;
    }
    if (floor_count <= 0 || links == nullptr || link_count <= 0) {
        return -1;
    }
    if (out_link_indices == nullptr || out_capacity <= 0) {
        return -1;
    }
    if (!floor_in_range(start_floor, floor_count) || !floor_in_range(end_floor, floor_count)) {
        return -1;
    }
    if (prefer < -1 || prefer > 1) {
        return -1;
    }
    if (start_floor == end_floor) {
        return 0;
    }

    std::vector<float> best_cost(static_cast<size_t>(floor_count), k_unreachable);
    std::vector<int> came_from(static_cast<size_t>(floor_count), -1);
    std::vector<int> came_link(static_cast<size_t>(floor_count), -1);
    std::vector<char> settled(static_cast<size_t>(floor_count), 0);
    best_cost[static_cast<size_t>(start_floor)] = 0.0f;

    for (int round = 0; round < floor_count; ++round) {
        int current = -1;
        float current_cost = k_unreachable;
        for (int floor = 0; floor < floor_count; ++floor) {
            if (settled[static_cast<size_t>(floor)] == 0 &&
                best_cost[static_cast<size_t>(floor)] < current_cost) {
                current_cost = best_cost[static_cast<size_t>(floor)];
                current = floor;
            }
        }

        if (current < 0) {
            break;
        }

        settled[static_cast<size_t>(current)] = 1;
        if (current == end_floor) {
            break;
        }

        for (int i = 0; i < link_count; ++i) {
            const NavFloorLink& link = links[i];
            if (!link_kind_allowed(link.kind, prefer)) {
                continue;
            }
            if (!floor_in_range(link.from_floor, floor_count) ||
                !floor_in_range(link.to_floor, floor_count)) {
                continue;
            }
            if (link.cost_m < 0.0f) {
                continue;
            }

            int other = -1;
            if (link.from_floor == current) {
                other = link.to_floor;
            } else if (link.to_floor == current) {
                other = link.from_floor;
            } else {
                continue;
            }

            if (settled[static_cast<size_t>(other)] != 0) {
                continue;
            }

            float candidate = current_cost + link.cost_m;
            if (candidate < best_cost[static_cast<size_t>(other)]) {
                best_cost[static_cast<size_t>(other)] = candidate;
                came_from[static_cast<size_t>(other)] = current;
                came_link[static_cast<size_t>(other)] = i;
            }
        }
    }

    if (came_link[static_cast<size_t>(end_floor)] < 0) {
        return -1;
    }

    std::vector<int> reversed;
    int cursor = end_floor;
    while (cursor != start_floor) {
        int link = came_link[static_cast<size_t>(cursor)];
        int previous = came_from[static_cast<size_t>(cursor)];
        if (link < 0 || previous < 0) {
            return -1;
        }
        reversed.push_back(link);
        cursor = previous;
        if (static_cast<int>(reversed.size()) > floor_count) {
            return -1;
        }
    }

    if (static_cast<int>(reversed.size()) > out_capacity) {
        return -1;
    }

    int total = static_cast<int>(reversed.size());
    for (int i = 0; i < total; ++i) {
        out_link_indices[i] = reversed[static_cast<size_t>(total - 1 - i)];
    }

    if (out_cost_m != nullptr) {
        *out_cost_m = best_cost[static_cast<size_t>(end_floor)];
    }

    return total;
}
