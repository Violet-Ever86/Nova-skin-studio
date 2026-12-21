cmake_minimum_required(VERSION 3.25)
project(NovaSkinStudio VERSION 0.1.0 LANGUAGES C CXX)

include(CTest)
find_package(nlohmann_json CONFIG REQUIRED)
find_package(PNG REQUIRED)
find_package(ZLIB REQUIRED)
find_package(libzip CONFIG REQUIRED)
find_path(PICOSHA2_INCLUDE_DIR picosha2.h REQUIRED)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_C_STANDARD 17)
set(CMAKE_C_VISIBILITY_PRESET hidden)
set(CMAKE_CXX_VISIBILITY_PRESET hidden)
set(CMAKE_VISIBILITY_INLINES_HIDDEN YES)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
if(MSVC)
  add_compile_options(/utf-8 /W4 $<$<COMPILE_LANGUAGE:CXX>:/permissive->)
  add_compile_definitions(NOMINMAX WIN32_LEAN_AND_MEAN)
else()
  add_compile_options(-Wall -Wextra -Wpedantic)
endif()

add_library(studio_core STATIC src/core/artwork.cpp src/core/layout.cpp src/core/motion.cpp src/core/transform.cpp)
target_include_directories(studio_core PUBLIC src)
add_library(studio_formats STATIC
  src/formats/archive.cpp
  src/formats/export.cpp
  src/formats/png.cpp
  src/formats/preview.cpp
  src/formats/project.cpp)
target_include_directories(studio_formats SYSTEM PRIVATE "${PICOSHA2_INCLUDE_DIR}")
option(STUDIO_BETA8 "Build the Windows 1.0.6.3-beta.8 compatibility exporter" OFF)
if(STUDIO_BETA8)
  target_compile_definitions(studio_formats PUBLIC STUDIO_BETA8)
endif()
target_link_libraries(studio_formats PUBLIC studio_core PRIVATE
  nlohmann_json::nlohmann_json libzip::zip PNG::PNG ZLIB::ZLIB)

add_library(nova_studio SHARED src/bridge.cpp)
target_compile_definitions(nova_studio PRIVATE NOVA_STUDIO_BUILD)
target_include_directories(nova_studio PUBLIC include)
target_link_libraries(nova_studio PRIVATE studio_formats)
set(NOVA_UI_DIR "" CACHE PATH "Optional nova-ui checkout for editor layout and contract tests")
if(NOVA_UI_DIR)
  add_library(studio_ui STATIC
    "${NOVA_UI_DIR}/src/model.cc" "${NOVA_UI_DIR}/src/layout.cc"
    "${NOVA_UI_DIR}/src/theme.cc" "${NOVA_UI_DIR}/src/skin_plan.cc")
  target_include_directories(studio_ui PUBLIC "${NOVA_UI_DIR}/include")
  target_sources(nova_studio PRIVATE src/preview_layout.cpp)
  target_compile_definitions(nova_studio PRIVATE STUDIO_WITH_NOVA_UI)
  target_link_libraries(nova_studio PRIVATE studio_ui nlohmann_json::nlohmann_json)
  install(FILES "${NOVA_UI_DIR}/../LICENSE.txt" DESTINATION share/licenses/nova-ui OPTIONAL)
endif()

install(TARGETS nova_studio RUNTIME DESTINATION bin LIBRARY DESTINATION lib)
if(DEFINED VCPKG_INSTALLED_DIR AND DEFINED VCPKG_TARGET_TRIPLET)
  foreach(package IN ITEMS libpng libzip nlohmann-json picosha2 zlib)
    install(FILES "${VCPKG_INSTALLED_DIR}/${VCPKG_TARGET_TRIPLET}/share/${package}/copyright"
      DESTINATION "share/licenses/${package}")
  endforeach()
endif()

if(BUILD_TESTING)
  foreach(name IN ITEMS project archive artwork layout motion transform export bridge)
    if(name STREQUAL "bridge")
      add_executable(bridge_test tests/bridge_test.c)
      target_link_libraries(bridge_test PRIVATE nova_studio)
    else()
      add_executable(${name}_test tests/${name}_test.cpp)
      target_link_libraries(${name}_test PRIVATE studio_formats)
    endif()
    target_compile_definitions(${name}_test PRIVATE
      STUDIO_FIXTURES="${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/grid-lamp")
    add_test(NAME ${name} COMMAND ${name}_test)
  endforeach()
  target_link_libraries(archive_test PRIVATE libzip::zip)
  target_link_libraries(artwork_test PRIVATE ZLIB::ZLIB)
  target_link_libraries(layout_test PRIVATE nlohmann_json::nlohmann_json)

  if(NOVA_UI_DIR)
    target_compile_definitions(bridge_test PRIVATE STUDIO_EXPECT_NOVA_UI)
    add_executable(nova_ui_test tests/nova_ui_test.cpp)
    target_link_libraries(nova_ui_test PRIVATE studio_ui studio_formats nlohmann_json::nlohmann_json libzip::zip)
    add_test(NAME nova_ui COMMAND nova_ui_test
      WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/appearance-v1")
  endif()
endif()
