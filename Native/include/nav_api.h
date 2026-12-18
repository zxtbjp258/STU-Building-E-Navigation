#pragma once

#if defined(_WIN32)
#  if defined(NAVCORE_EXPORTS)
#    define NAV_API __declspec(dllexport)
#  else
#    define NAV_API __declspec(dllimport)
#  endif
#else
#  define NAV_API __attribute__((visibility("default")))
#endif

extern "C" {

struct NavVec3 {
    float x;
    float y;
    float z;
};

NAV_API const char* nav_version(void);

/* Drops points that sit within 0.05 m of the straight span between kept
   neighbors. Writes the kept points and their length in meters.
   Returns the kept count, or -1 when the output buffer is too small. */
NAV_API int nav_simplify_path(
    const NavVec3* in_points,
    int in_count,
    NavVec3* out_points,
    int out_capacity,
    float* out_length_m);

/* One vertical connector between two storeys: a stair flight or an elevator.
   kind 0 = stairs, kind 1 = elevator. cost_m is the walking-equivalent cost the
   router minimises, so an elevator is cheaper than walking a full flight. */
struct NavFloorLink {
    int kind;
    int from_floor;
    int to_floor;
    float cost_m;
};

/* Which storey a world-space height belongs to. Floors are numbered from 0 at
   base_y and stack every storey_height meters. Returns -1 for a bad height. */
NAV_API int nav_floor_of(float y, float base_y, float storey_height);

/* Plans the storey sequence between two floors over the given links.
   prefer -1 = any connector, 0 = stairs only, 1 = elevator only.
   Writes the link indices in travel order and their summed cost.
   Returns the link count, 0 when both floors match, or -1 when unreachable. */
NAV_API int nav_plan_route(
    int floor_count,
    const NavFloorLink* links,
    int link_count,
    int start_floor,
    int end_floor,
    int prefer,
    int* out_link_indices,
    int out_capacity,
    float* out_cost_m);

}
