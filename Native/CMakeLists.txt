cmake_minimum_required(VERSION 3.21)
project(navcore LANGUAGES CXX)

add_library(navcore SHARED
    src/nav_version.cpp
    src/nav_path.cpp
    src/nav_route.cpp
)
target_include_directories(navcore PUBLIC include)
target_compile_features(navcore PUBLIC cxx_std_17)
target_compile_definitions(navcore PRIVATE NAVCORE_EXPORTS)

if(NOT WIN32)
    target_compile_options(navcore PRIVATE -fvisibility=hidden)
endif()

set_target_properties(navcore PROPERTIES
    OUTPUT_NAME "navcore"
    PREFIX ""
)
if(ANDROID)
    set_target_properties(navcore PROPERTIES PREFIX "lib")
endif()
