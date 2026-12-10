#include <cstdlib>
#include <cassert>
#include <set>
#include <utility>
#include "../firmware/Dial/Controls.h"
int main(){
    RightButton key;
    assert(key.update(true,0)==Press::None);
    key.update(false,5);key.update(true,100);
    assert(key.update(true,1100)==Press::Home);
    assert(key.update(false,1200)==Press::None);
    key.update(true,1250);assert(key.update(false,1300)==Press::Short);
    key.update(true,1500);key.reset();assert(key.update(false,1510)==Press::None);
    Pickup p;p.arm(25);
    for(int i=0;i<15;i++)assert(p.sample(80)==-1);
    for(int i=0;i<40;i++)p.sample(25);
    assert(p.taken);p.arm(70);assert(p.sample(25)==-1 && !p.taken);
    std::set<std::pair<int,int>> coords;
    for(int i=0;i<37;i++){int x,y;hexPosition(i,x,y);coords.insert({x,y});}
    assert(coords.size()==37);
}

