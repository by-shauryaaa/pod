# Builds pod's speech engine: transcribe.cpp and ggml (both MIT) linked into one DLL with no other files to ship.
# transcribe.cpp itself is not in this repo. The workflow checks out the exact commit named there.
cmake_minimum_required(VERSION 3.24)

set(CMAKE_POLICY_DEFAULT_CMP0091 NEW)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded" CACHE STRING "" FORCE) # No Visual C++ runtime to install.
project(pod_speech C CXX)

if(NOT TRANSCRIBE_DIR)
    message(FATAL_ERROR "Pass -DTRANSCRIBE_DIR=<transcribe.cpp checkout>")
endif()

set(TRANSCRIBE_BUILD_SHARED OFF CACHE BOOL "" FORCE)
set(TRANSCRIBE_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(TRANSCRIBE_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
set(TRANSCRIBE_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
set(TRANSCRIBE_INSTALL OFF CACHE BOOL "" FORCE)
set(GGML_NATIVE OFF CACHE BOOL "" FORCE) # Never tune for the build machine.

# transcribe.cpp finds its headers from the top-level project, which is this one.
include_directories("${TRANSCRIBE_DIR}/include" "${TRANSCRIBE_DIR}/src")
add_subdirectory("${TRANSCRIBE_DIR}" transcribe EXCLUDE_FROM_ALL)

# The .def file pulls the functions pod calls out of the static library and exports only those.
add_library(pod_speech SHARED pod_speech.c pod-speech.def)
target_link_libraries(pod_speech PRIVATE transcribe)
set_target_properties(pod_speech PROPERTIES OUTPUT_NAME pod-speech LINKER_LANGUAGE CXX
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/out")
