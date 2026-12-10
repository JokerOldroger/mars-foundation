idf_component_register(SRCS "src/ChainCommon/ChainCommon.cpp" "src/ChainJoystick/ChainJoystick.cpp"
    INCLUDE_DIRS "src" REQUIRES driver esp_timer freertos)

