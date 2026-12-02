add_library(si3d SHARED
    src/core/si3d.cpp
    src/core/scene.cpp
    src/render/viewport_gl.cpp
    src/render/mesh.cpp
    src/runtime/runtime.cpp
)

target_include_directories(si3d PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/include)
target_compile_definitions(si3d PRIVATE SI3D_ENGINE_BUILD=1)

# opengl32/gdi32/user32 ship with Windows; the viewport hosts a real GL context.
target_link_libraries(si3d PRIVATE opengl32 gdi32 user32)

set_target_properties(si3d PROPERTIES
    CXX_STANDARD 20
    CXX_STANDARD_REQUIRED ON
    PREFIX ""                 # si3d.dll, not libsi3d.dll
)

# Multi-config generators append the config name to *_OUTPUT_DIRECTORY,
# so pin each config explicitly to a single flat bin/ folder.
foreach(cfg Debug Release RelWithDebInfo MinSizeRel)
    string(TOUPPER ${cfg} CFG)
    set_target_properties(si3d PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY_${CFG} "${SI3D_BIN_DIR}"
        LIBRARY_OUTPUT_DIRECTORY_${CFG} "${SI3D_BIN_DIR}"
        ARCHIVE_OUTPUT_DIRECTORY_${CFG} "${SI3D_BIN_DIR}")
endforeach()
