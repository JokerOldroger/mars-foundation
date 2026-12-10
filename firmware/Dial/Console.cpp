#include <M5Dial.h>
#include <WiFi.h>
#include <WebSocketsClient.h>
#include <ArduinoJson.h>
#include <Preferences.h>
#include <Adafruit_NeoPixel.h>
#include <esp_now.h>
#include <esp_wifi.h>
#include <esp_mac.h>
#include <mbedtls/md.h>
#include "Radio.h"
#include "Controls.h"
#include "Canvas.h"

// HOME, PAINT, POINTER, GIT, REVIEW
enum Page { HOME,PAINT,POINTER,GIT,REVIEW };
Page page=HOME;
Preferences prefs;
WebSocketsClient ws;
Adafruit_NeoPixel hex(37,13,NEO_GRB+NEO_KHZ800),strip(14,2,NEO_GRB+NEO_KHZ800);
M5Canvas screen(&M5Dial.Display);
QueueHandle_t radioQueue;
RadioFrame radio;
RightButton rightKey;
Pickup fader;
String session,nonce,mac,key,widget,widgetValue,gitName,gitBranch,gitDest,gitMessage,repo,preview,reviewMessage;
String serialLine;
constexpr char dialVersion[]="0.2.0";
JsonDocument pending;
uint32_t pendingAt=0,menuAt=0,timerAt=0,timerLeft=1500000,radioSession=0,lastRadio=0,lastBeat=0,lastTelemetry=0,lastPeerScan=0;
uint32_t peerBoot=0,peerSeq=0,tx=0,rx=0,receivedAt=0;
uint8_t peer[6],radioKey[16],keys=0;
bool usbControl=false;
bool radioReady=false,online=false,auth=false,waitRelease=true,dirty=true,menu=false,running=false,speedMode=false,test=false,stroking=false,previousTouch=false;
int lowMv=0,highMv=3100,rawMv=0;
int selection=0,color=0,cursor=18,brightness=20,speed=45,volume=-1,heldVolume=-1,walk=-1,encoder=0;
unsigned long sentVolumeAt=0,widgetSeen=0;
PaintCanvas canvas;

const uint32_t palette[]={0xff4060,0xffa020,0xffdc40,0x48df90,0x27ccff,0x9c65ff,0xffffff,0};
const int iconX[]={48,94,146,192},iconY[]={171,198,198,171};
String randomHex(){char s[17];snprintf(s,sizeof(s),"%08lX%08lX",(unsigned long)esp_random(),(unsigned long)esp_random());return s;}
String signFrame(const String& direction,const String& id,uint32_t seq,const String& body){
    String msg=direction+"|"+id+"|"+String(seq)+"|"+body;uint8_t hash[32];
    mbedtls_md_hmac(mbedtls_md_info_from_type(MBEDTLS_MD_SHA256),(const uint8_t*)key.c_str(),key.length(),(const uint8_t*)msg.c_str(),msg.length(),hash);
    char out[65];for(int i=0;i<32;i++)sprintf(out+i*2,"%02X",hash[i]);return String(out);
}
void sendTransport(String &s){
    if(usbControl)Serial.println(s);else ws.sendTXT(s);
}
void sendFrame(JsonDocument &j){
    if(!auth)return;
    String body;serializeJson(j,body);JsonDocument frame;frame["session"]=session;frame["seq"]=++tx;
    frame["body"]=body;frame["tag"]=signFrame("D",session,tx,body);String s;serializeJson(frame,s);sendTransport(s);
}
void action(const char* op,int v=0,int x=0,int y=0){
    JsonDocument j;j["op"]=op;j["v"]=v;
    if(!strcmp(op,"move")){j["x"]=x;j["y"]=y;}
    if(!strcmp(op,"push")||!strcmp(op,"fetch")){j["repo"]=repo;j["preview"]=preview;}
    sendFrame(j);
}
bool isVolume(){return page!=PAINT && !(page==POINTER&&speedMode);}
void rearm(){fader.arm(isVolume()?volume:page==PAINT?brightness:speed);}
void change(Page next){
    if(page==POINTER)action("release");
    page=next;speedMode=false;menu=false;walk=-1;waitRelease=true;rightKey.reset();dirty=true;rearm();
    if(next==GIT)action("repo");if(next==REVIEW)action("review");
}
void hostEvent(WStype_t type,uint8_t* payload,size_t len){
    if(type==WStype_DISCONNECTED){auth=false;online=false;waitRelease=true;rightKey.reset();volume=-1;heldVolume=-1;test=false;session="";rearm();dirty=true;return;}
    if(type==WStype_CONNECTED){
        nonce=randomHex();auth=online=false;rx=tx=0;receivedAt=millis();waitRelease=true;rightKey.reset();
        JsonDocument hi;hi["mac"]=mac;hi["nonce"]=nonce;hi["proto"]=1;String s;serializeJson(hi,s);sendTransport(s);return;
    }
    if(type!=WStype_TEXT)return;
    JsonDocument frame,j;if(deserializeJson(frame,payload,len))return;
    String id=frame["session"]|"",body=frame["body"]|"";uint32_t seq=frame["seq"]|0U;
    if((!auth && (!id.startsWith(nonce)||id.length()!=48||seq!=0)) ||
       (auth && (id!=session || seq!=rx+1)) || signFrame("S",id,seq,body)!=(frame["tag"]|"")){
        Serial.println("{\"status\":\"auth-failed\"}");if(usbControl){usbControl=false;hostEvent(WStype_DISCONNECTED,nullptr,0);}else ws.disconnect();return;
    }
    if(deserializeJson(j,body))return;rx=seq;receivedAt=millis();
    if(!auth){session=id;auth=true;action("ready");return;}
    if(!online){online=true;waitRelease=true;rightKey.reset();rearm();if(!usbControl)Serial.println("{\"status\":\"wireless-ok\"}");}
    int vol=j["vol"]|-1;
    if(vol==heldVolume || millis()-sentVolumeAt>600)heldVolume=-1;
    if(vol!=volume && heldVolume<0){volume=vol;if(isVolume() && (!fader.taken||abs(fader.target-vol)>1))fader.arm(vol);}
    String w=j["widget"]|"Timer";if(w!=widget){widget=w;prefs.putString("widget",widget);}
    widgetValue=j["value"]|"";widgetSeen=millis();
    repo=j["repo"]|"";preview=j["preview"]|"";gitName=j["name"]|"";gitBranch=j["branch"]|"";gitDest=j["dest"]|"";
    gitMessage=j["git"]|"";reviewMessage=j["review"]|"";bool incomingTest=(j["test"]|0)!=0;
    if(test!=incomingTest){test=incomingTest;waitRelease=true;rightKey.reset();rearm();}
    String instruction=j["command"]|"";
    if(test && instruction=="low"){lowMv=rawMv;prefs.putInt("lowMv",lowMv);rearm();}
    if(test && instruction=="high" && rawMv>lowMv+100){highMv=rawMv;prefs.putInt("highMv",highMv);rearm();}
    dirty=true;
}
void networkEvent(WStype_t type,uint8_t* payload,size_t len){
    if(!usbControl)hostEvent(type,payload,len);
}
void leds(){
    for(int i=0;i<37;i++){
        uint32_t c=walk>=0?(i==walk?0xffffff:0):canvas.pixels[i];
        hex.setPixelColor(i,PaintCanvas::output(c,brightness));
    }
    hex.show();
}
void preset(bool flower){
    canvas.beginStroke();memset(canvas.pixels,0,sizeof(canvas.pixels));
    const int petals[]={5,7,11,12,16,17,19,20,24,25,29,31},heart[]={5,7,10,11,12,13,16,17,18,19,20,23,24,25,26,30};
    if(flower){canvas.pixels[18]=0xffce19;for(int i:petals)canvas.pixels[i]=0xf45aab;}
    else for(int i:heart)canvas.pixels[i]=0xfc254b;
    leds();dirty=true;
}
void draw(){
    screen.fillScreen(0x0023);screen.setTextDatum(middle_center);screen.setTextColor(TFT_WHITE);screen.setFont(&fonts::Font2);
    if(pendingAt){screen.drawString(prefs.isKey("pair")?"Replace PC settings?":"Pair with this PC?",120,77);screen.drawString(pending["op"]=="setup-usb"?"USB control":(pending["host"]|""),120,108);screen.drawString("Tap to confirm",120,160);}
    else if(page==HOME){
        bool timer=widget=="Timer";
        screen.drawCircle(120,64,17,TFT_CYAN);screen.drawLine(120,64,120,53,TFT_CYAN);screen.drawLine(120,64,128,68,TFT_CYAN);
        String value=widgetValue;if(timer){uint32_t sec=(timerLeft+999)/1000;char clock[12];snprintf(clock,sizeof(clock),"%02u:%02u",(unsigned)(sec/60),(unsigned)(sec%60));value=clock;}
        else if(!online||millis()-widgetSeen>1800000)value="Stale";
        screen.setTextSize(timer?3:2);screen.drawString(value,120,116);screen.setTextSize(1);
        if(!menu && key.isEmpty())screen.drawString("Set up USB / Wi-Fi on PC",120,176);
        if(menu)for(int i=0;i<4;i++){
            int x=iconX[i],y=iconY[i];uint16_t colors[]={TFT_CYAN,TFT_ORANGE,TFT_GREEN,TFT_BLUE};screen.fillCircle(x,y,16,colors[i]);
            if(i==0){screen.drawLine(x-7,y+7,x+6,y-7,TFT_WHITE);screen.drawCircle(x-6,y+6,3,TFT_WHITE);}
            if(i==1){screen.drawRoundRect(x-6,y-9,13,19,6,TFT_WHITE);screen.drawLine(x-5,y-2,x+5,y-2,TFT_WHITE);}
            if(i==2){screen.drawLine(x-4,y-7,x-4,y+7,TFT_WHITE);screen.drawLine(x-4,y+4,x+6,y-4,TFT_WHITE);for(int k:{-7,7})screen.drawCircle(x-4,y+k,2,TFT_WHITE);screen.drawCircle(x+6,y-4,2,TFT_WHITE);}
            if(i==3){screen.drawRect(x-7,y-9,12,16,TFT_WHITE);screen.drawCircle(x+4,y+3,4,TFT_WHITE);screen.drawLine(x+6,y+6,x+10,y+10,TFT_WHITE);}
            if(i==selection)screen.fillCircle(x,y-21,3,TFT_WHITE);
        }
    }else if(page==PAINT){
        screen.drawString("Heart    Flower    Test",120,24);
        for(int i=0;i<37;i++){int x,y;hexPosition(i,x,y);uint32_t c=canvas.pixels[i];screen.fillCircle(x,y,10,c?screen.color888(c>>16,c>>8,c):0x2106);if(i==cursor||i==walk)screen.drawCircle(x,y,12,TFT_WHITE);}
        screen.drawString(walk>=0?String(walk+1):"Ink "+String(color+1),120,212);
    }else if(page==GIT){
        screen.drawString(gitName,120,62);screen.drawString(gitBranch,120,88);screen.drawString(gitDest,120,115);
        screen.drawString(online?gitMessage:"PC offline",120,147);screen.drawString("Fetch     Push",120,184);
    }else if(page==REVIEW){screen.drawString("Review",120,68);screen.setFont(&fonts::efontCN_14);screen.setTextWrap(true);screen.setCursor(38,108);screen.print(reviewMessage);}
    else{screen.drawString("Pointer",120,80);screen.drawString(speedMode?"Fader: speed":"Fader: volume",120,140);screen.drawString("Tap to switch",120,170);}
    screen.pushSprite(0,0);dirty=false;
}

#include "Runtime.h"
