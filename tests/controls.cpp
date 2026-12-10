#include <cstdlib>
#include <cassert>
#include <set>
#include "../firmware/Dial/Canvas.h"
#include <utility>
#include "../firmware/Dial/Controls.h"
int main(){
    PaintCanvas canvas;
    canvas.beginStroke();
    canvas.pixels[1]=0xff8040;
    canvas.pixels[2]=0xff8040;
    assert(canvas.output(canvas.pixels[1],50)==0x7f4020);
    assert(canvas.pixels[1]==0xff8040);
    canvas.undo();assert(canvas.pixels[1]==0 && canvas.pixels[2]==0);
    RightButton key;
    assert(key.update(true,0)==Press::None);
    key.update(false,5);key.update(true,100);
    assert(key.update(true,1100)==Press::Home);
    assert(key.update(false,1200)==Press::None);
    key.update(true,1250);assert(key.update(false,1300)==Press::Short);
    key.update(true,1500);key.reset();assert(key.update(false,1510)==Press::None);
    int pushes=0,returns=0;
    key.reset();key.update(false,2000);
    for(unsigned t=2020;t<=3220;t+=20){
        const auto event=key.update(t<3220,t);
        if(event==Press::Short)pushes++;
        if(event==Press::Home)returns++;
    }
    assert(pushes==0 && returns==1);
    Pickup p;p.arm(25);
    for(int i=0;i<15;i++)assert(p.sample(80)==-1);
    for(int i=0;i<40;i++)p.sample(25);
    assert(p.taken);p.arm(70);assert(p.sample(25)==-1 && !p.taken);
    std::set<std::pair<int,int>> coords;
    for(int i=0;i<37;i++){int x,y;hexPosition(i,x,y);coords.insert({x,y});}
    assert(coords.size()==37);
}



