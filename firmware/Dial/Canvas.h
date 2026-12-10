#pragma once
#include <stdint.h>
#include <string.h>

struct PaintCanvas {
    uint32_t pixels[37]{};
    uint32_t history[12][37]{};
    int count=0;

    void beginStroke(){
        if(count==12){
            memmove(history,history+1,11*sizeof(pixels));
            count--;
        }
        memcpy(history[count++],pixels,sizeof(pixels));
    }

    void undo(){
        if(count>0)memcpy(pixels,history[--count],sizeof(pixels));
    }

    static uint32_t output(uint32_t rgb,int percent){
        uint32_t red=((rgb>>16)&255)*percent/100;
        uint32_t green=((rgb>>8)&255)*percent/100;
        uint32_t blue=(rgb&255)*percent/100;
        return (red<<16)|(green<<8)|blue;
    }
};

