#pragma once
#include <stdint.h>
// Encrypted unicast. Each Dial radio session is challenged independently.
struct __attribute__((packed)) RadioFrame {
    uint32_t magic = 0x314C4144;
    uint32_t session = 0, boot = 0, seq = 0;
    uint8_t kind = 0, keys = 0;
    int8_t x = 0, y = 0;
    uint8_t joystick = 0, version = 0, protocol = 1, firmware = 1;
};
inline bool decodeHex(const char *s, uint8_t *out, unsigned count) {
    if (strlen(s) != count*2) return false;
    for (unsigned i=0;i<count;i++) {
        char pair[3]={s[2*i],s[2*i+1],0};
        char *end=nullptr;
        out[i]=strtoul(pair,&end,16);
        if (*end) return false;
    }
    return true;
}

