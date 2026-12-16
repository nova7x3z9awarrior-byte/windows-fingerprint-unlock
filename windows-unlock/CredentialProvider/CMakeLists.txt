cmake_minimum_required(VERSION 3.20)
project(FingerUnlockProvider LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_library(FingerUnlockProvider SHARED
    Dll.cpp
    CUnlockProvider.cpp
    CUnlockCredential.cpp
    Helpers.cpp
    FingerUnlock.def
    Dll.h
    Helpers.h
    CUnlockProvider.h
    CUnlockCredential.h
    guid.h
)

target_compile_definitions(FingerUnlockProvider PRIVATE
    UNICODE
    _UNICODE
    NOMINMAX
)

target_link_libraries(FingerUnlockProvider PRIVATE
    credui
    secur32
    shlwapi
    advapi32
    ole32
    uuid
    user32
)

set_target_properties(FingerUnlockProvider PROPERTIES
    OUTPUT_NAME "FingerUnlockProvider"
    PREFIX ""
)
