#pragma once
#include <stdint.h>
#include <math.h>
enum class Press { None, Short, Home };
class RightButton {
    bool previous=false, consumed=false, waiting=true;
    uint32_t start=0;
public:
    void reset(){waiting=true;previous=false;consumed=false;}
    Press update(bool down,uint32_t now){
        if(waiting){if(!down)waiting=false;return Press::None;}
        Press event=Press::None;
        if(down&&!previous){start=now;consumed=false;}
        if(previous&&!consumed && now-start>=1000){consumed=true;event=Press::Home;}
        if(previous&&!down&&!consumed)event=Press::Short;
        previous=down;return event;
    }
};
class Pickup {
    bool hasSample=false;
    float filtered=0;
    int previous=0,lastOutput=-1;
public:
    bool taken=false;
    int target=-1,position=0;
    void arm(int newTarget){target=newTarget;taken=false;lastOutput=-1;}
    int sample(float raw){
        filtered=hasSample?filtered*0.72f+raw*0.28f:raw;
        position=(int)lroundf(filtered);
        bool crossed=hasSample && (previous-target)*(position-target)<0;
        previous=position;hasSample=true;
        if(target<0)return -1;
        if(!taken && (abs(position-target)<=1||crossed)){taken=true;lastOutput=position;return -1;}
        if(!taken || position==lastOutput || (abs(position-lastOutput)<2 && position!=0 && position!=100))return -1;
        lastOutput=target=position;return position;
    }
};
inline int rowSize(int r){return 7-abs(3-r);}
inline void hexPosition(int i,int &x,int &y){
    int row=0;
    while(i>=rowSize(row)){i-=rowSize(row);++row;}
    x=120+(2*i-rowSize(row)+1)*13;y=116+(row-3)*23;
}

