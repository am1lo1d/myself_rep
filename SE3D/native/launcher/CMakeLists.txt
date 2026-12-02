add_executable(SE3D WIN32 launcher.cpp launcher.rc)

target_include_directories(SE3D PRIVATE ${CMAKE_SOURCE_DIR}/engine/include)
target_link_libraries(SE3D PRIVATE user32 gdi32 gdiplus shell32)

target_compile_definitions(SE3D PRIVATE UNICODE _UNICODE)
target_compile_options(SE3D PRIVATE /utf-8)

set_target_properties(SE3D PROPERTIES
    OUTPUT_NAME "SE3D"
    WIN32_EXECUTABLE TRUE
)

foreach(cfg Debug Release RelWithDebInfo MinSizeRel)
    string(TOUPPER ${cfg} CFG)
    set_target_properties(SE3D PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY_${CFG} "${SE3D_BIN_DIR}")
endforeach()
