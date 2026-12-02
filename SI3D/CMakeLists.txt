cmake_minimum_required(VERSION 3.20)

project(SE3D LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_C_STANDARD 11)

if(MSVC)
  add_compile_options(/W4 /permissive- /utf-8 /Zc:__cplusplus)
  add_compile_definitions(_CRT_SECURE_NO_WARNINGS NOMINMAX WIN32_LEAN_AND_MEAN)
endif()

set(SE3D_BIN_DIR "${CMAKE_SOURCE_DIR}/bin" CACHE PATH "Runtime output directory")

add_subdirectory(engine)
add_subdirectory(native/launcher)
