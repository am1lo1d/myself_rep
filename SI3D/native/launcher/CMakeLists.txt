add_executable(SI3D WIN32 launcher.cpp launcher.rc)

target_include_directories(SI3D PRIVATE ${CMAKE_SOURCE_DIR}/engine/include)
target_link_libraries(SI3D PRIVATE user32 gdi32 gdiplus shell32)

target_compile_definitions(SI3D PRIVATE UNICODE _UNICODE)
target_compile_options(SI3D PRIVATE /utf-8)

set_target_properties(SI3D PROPERTIES
    OUTPUT_NAME "SI3D"
    WIN32_EXECUTABLE TRUE
)

foreach(cfg Debug Release RelWithDebInfo MinSizeRel)
    string(TOUPPER ${cfg} CFG)
    set_target_properties(SI3D PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY_${CFG} "${SI3D_BIN_DIR}")
endforeach()
