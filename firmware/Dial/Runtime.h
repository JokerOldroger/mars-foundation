void radioReceive(const esp_now_recv_info_t* info,const uint8_t* data,int len){
    if(memcmp(info->src_addr,peer,6)||len!=sizeof(RadioFrame))return;
    RadioFrame f;memcpy(&f,data,len);
    if(f.magic==RadioFrame{}.magic && f.protocol==1 && f.kind==2)xQueueSend(radioQueue,&f,0);
}
void radioTick(){
    uint32_t now=millis();
    if(radioReady && now-lastBeat>=70){
        lastBeat=now;RadioFrame b;b.kind=1;b.session=radioSession;esp_now_send(peer,(uint8_t*)&b,sizeof(b));
    }
    if(lastRadio && now-lastRadio>320){
        action("release");radioSession=esp_random();peerSeq=peerBoot=lastRadio=keys=0;waitRelease=true;rightKey.reset();radio={};
    }
    RadioFrame f;
    while(xQueueReceive(radioQueue,&f,0)){
        if(f.session!=radioSession)continue;
        if(peerBoot && f.boot!=peerBoot){action("release");radioSession=esp_random();peerSeq=peerBoot=0;waitRelease=true;rightKey.reset();continue;}
        if(f.seq<=peerSeq)continue;
        peerSeq=f.seq;peerBoot=f.boot;lastRadio=now;radio=f;
        if(waitRelease){if(!f.keys){waitRelease=false;rightKey.update(false,now);}keys=f.keys;continue;}
        bool left=f.keys&1,wasLeft=keys&1;
        auto press=rightKey.update(f.keys&2,now);keys=f.keys;
        if(press==Press::Home){change(HOME);continue;}
        if(press==Press::Short){
            if(page==HOME)action("mute");if(page==POINTER)action("right");
            if(page==GIT)action("push");if(page==REVIEW)action("done");
            if(page==PAINT){canvas.undo();leds();}
        }
        if(left&&!wasLeft&&page==POINTER)action("down");
        if(!left&&wasLeft){
            if(page==HOME&&menu)change((Page)(selection+1));
            else if(page==POINTER)action("up");
            else if(page==GIT)action("fetch");
            else if(page==REVIEW)action("detail");
            else if(page==PAINT){canvas.beginStroke();canvas.pixels[cursor]=palette[color];leds();}
        }

        int x=abs(f.x)>15?f.x:0,y=abs(f.y)>15?f.y:0;
        if((x||y)&&page==POINTER)action("move",0,x*(5+speed)/420,y*(5+speed)/420);
        if((x||y)&&page==PAINT && now-lastPeerScan>170){
            lastPeerScan=now;int cx,cy;hexPosition(cursor,cx,cy);
            int best=cursor;float score=999;
            for(int i=0;i<37;i++){int px,py;hexPosition(i,px,py);int dx=px-cx,dy=py-cy;
                if(i==cursor||dx*dx+dy*dy>820||dx*x+dy*y<=0)continue;
                float err=abs(dx*y-dy*x)/(float)(dx*x+dy*y);if(err<score){best=i;score=err;}}
            cursor=best;
        }
        if(f.keys||wasLeft||press!=Press::None||x||y)dirty=true;
    }
}
void usbTick(){
    while(Serial.available()){
        char c=Serial.read();
        static bool overflow=false;
        if(c!='\n'){
            if(serialLine.length()<8192)serialLine+=c;else overflow=true;
            continue;
        }
        String line=std::move(serialLine);serialLine="";
        if(overflow){overflow=false;continue;}
        JsonDocument cmd;if(deserializeJson(cmd,line))continue;
        String op=cmd["op"]|"";
        if(op=="hello")Serial.printf("{\"device\":\"Dial\",\"fw\":\"%s\",\"proto\":1,\"usb_control\":1,\"paired\":%d,\"mac\":\"%s\"}\n",dialVersion,key.length()?1:0,mac.c_str());
        if(op=="usb-open" && key.length()){
            if(!usbControl && (auth || WiFi.status()==WL_CONNECTED))ws.disconnect();
            hostEvent(WStype_DISCONNECTED,nullptr,0);
            usbControl=true;hostEvent(WStype_CONNECTED,nullptr,0);
        }
        if(usbControl && op=="usb-close"){usbControl=false;hostEvent(WStype_DISCONNECTED,nullptr,0);}
        if(usbControl && cmd["session"].is<const char*>())
            hostEvent(WStype_TEXT,(uint8_t*)line.c_str(),line.length());
        if(op=="setup-usb" && strlen(cmd["key"]|"")==64 && strlen(cmd["radio"]|"")==32){
            pending.set(cmd);pendingAt=millis();dirty=true;
        }
        if(op=="scan"){JsonDocument res;auto a=res["ssids"].to<JsonArray>();int n=WiFi.scanNetworks(false,true);for(int i=0;i<n;i++)a.add(WiFi.SSID(i));WiFi.scanDelete();serializeJson(res,Serial);Serial.println();}
        if(op=="peer-update" && key.length() && key==cmd["key"].as<String>()){
            uint8_t newPeer[6],newKey[16];
            if(decodeHex(cmd["peer"]|"",newPeer,6) && decodeHex(cmd["radio"]|"",newKey,16)){
                deserializeJson(pending,prefs.getString("pair","{}"));
                pending["peer"]=cmd["peer"];pending["radio"]=cmd["radio"];pendingAt=millis();dirty=true;
            }
        }
        if(op=="setup" && strlen(cmd["key"]|"")==64 && strlen(cmd["ssid"]|"")<=32 && strlen(cmd["host"]|"")>0){pending.set(cmd);pendingAt=millis();dirty=true;}
    }
    if(pendingAt && millis()-pendingAt>30000){pending.clear();pendingAt=0;dirty=true;}
}
void savePair(){
    if(pending["op"]=="setup-usb"){
        JsonDocument pair;if(key==pending["key"].as<String>())deserializeJson(pair,prefs.getString("pair","{}"));
        key=pending["key"].as<String>();pair["key"]=key;
        pair["radio"]=pending["radio"];pair["peer"]=pending["peer"];
        String text;serializeJson(pair,text);prefs.putString("pair",text);
        pending.clear();pendingAt=0;dirty=true;Serial.println("{\"status\":\"usb-paired\"}");return;
    }
    String text;serializeJson(pending,text);
    prefs.putString("pair",text);Serial.println("{\"status\":\"saved\"}");Serial.flush();delay(100);ESP.restart();
}
void inputs(){
    auto t=M5Dial.Touch.getDetail();bool touch=t.isPressed();
    int rot=M5Dial.Encoder.read()/4;int delta=rot-encoder;encoder=rot;
    if(pendingAt){if(t.wasPressed())savePair();return;}
    if(delta){
        int d=delta>0?1:-1;
        if(page==HOME){selection=menu?(selection+d+4)%4:0;menu=true;menuAt=millis();}
        if(page==PAINT){if(walk>=0){walk=(walk+d+37)%37;leds();}else color=(color+d+8)%8;}
        if(page==POINTER)action("wheel",delta);if(page==GIT)action("repo",d);if(page==REVIEW)action("review",d);dirty=true;
    }
    if(page==HOME&&menu&&millis()-menuAt>3500){menu=false;dirty=true;}
    if(t.wasPressed()){
        if(page==HOME){
            if(menu){for(int i=0;i<4;i++)if(sq(t.x-iconX[i])+sq(t.y-iconY[i])<400){change((Page)(i+1));break;}}
            else if(widget=="Timer"){if(timerLeft==0)timerLeft=1500000;running=!running;timerAt=millis();}
        }else if(page==POINTER){speedMode=!speedMode;rearm();}
        else if(page==PAINT && t.y<38){
            if(t.x>145){walk=walk<0?0:-1;leds();}
            else{walk=-1;preset(t.x>93);}
        }
        dirty=true;
    }
    if(page==PAINT && touch && t.y>=38 && walk<0){
        static int oldX,oldY;
        int startX=stroking?oldX:t.x,startY=stroking?oldY:t.y;
        if(!stroking)canvas.beginStroke();
        stroking=true;oldX=t.x;oldY=t.y;
        for(int i=0;i<37;i++){
            int x,y;hexPosition(i,x,y);float dx=t.x-startX,dy=t.y-startY;
            float f=constrain(((x-startX)*dx+(y-startY)*dy)/max(1.f,dx*dx+dy*dy),0.f,1.f);
            if(sq(x-startX-f*dx)+sq(y-startY-f*dy)<135){canvas.pixels[i]=palette[color];cursor=i;}
        }
        leds();dirty=true;
    }
    if(!touch)stroking=false;
}
void setup(){
    auto config=M5.config();M5Dial.begin(config,true,false);Serial.begin(115200);
    screen.setColorDepth(16);screen.createSprite(240,240);
    prefs.begin("dialconsole");widget=prefs.getString("widget","Timer");
    lowMv=prefs.getInt("lowMv",0);highMv=prefs.getInt("highMv",3100);
    brightness=prefs.getInt("light",20);speed=prefs.getInt("speed",45);
    hex.begin();strip.begin();hex.clear();hex.show();strip.setBrightness(18);strip.clear();strip.show();
    WiFi.persistent(false);WiFi.mode(WIFI_STA);WiFi.setSleep(false);// The STA driver may still be starting during USB-only boot.
    uint8_t stationMac[6]{};
    if(esp_read_mac(stationMac,ESP_MAC_WIFI_STA)==ESP_OK){
        char identity[13];
        snprintf(identity,sizeof(identity),"%02X%02X%02X%02X%02X%02X",stationMac[0],stationMac[1],stationMac[2],stationMac[3],stationMac[4],stationMac[5]);
        mac=identity;
    }
    JsonDocument pair;deserializeJson(pair,prefs.getString("pair","{}"));
    key=pair["key"]|"";radioSession=esp_random();radioQueue=xQueueCreate(16,sizeof(RadioFrame));
    if(esp_now_init()==ESP_OK && decodeHex(pair["peer"]|"",peer,6)&&decodeHex(pair["radio"]|"",radioKey,16)){
        esp_now_peer_info_t p{};memcpy(p.peer_addr,peer,6);memcpy(p.lmk,radioKey,16);p.encrypt=true;
        radioReady=esp_now_add_peer(&p)==ESP_OK;esp_now_register_recv_cb(radioReceive);
    }
    if(key.length() && strlen(pair["ssid"]|"") && strlen(pair["host"]|"")){
        WiFi.onEvent([](WiFiEvent_t event,WiFiEventInfo_t info){
            if(event==ARDUINO_EVENT_WIFI_STA_GOT_IP)Serial.println("{\"status\":\"joined\"}");
            if(event==ARDUINO_EVENT_WIFI_STA_DISCONNECTED){
                int reason=info.wifi_sta_disconnected.reason;
                Serial.printf("{\"status\":\"%s\"}\n",(reason==202||reason==15)?"bad-password":"wifi-failed");
            }
        });
        WiFi.begin(pair["ssid"].as<const char*>(),pair["pass"].as<const char*>());
        ws.begin(String(pair["host"]|""),8765,"/dial");ws.onEvent(networkEvent);ws.setReconnectInterval(1200);
    }
    rearm();draw();
}
void loop(){
    uint32_t now=millis();M5Dial.update();usbTick();
    if(!usbControl && key.length() && WiFi.status()==WL_CONNECTED)ws.loop();
    if((auth||usbControl) && ((!usbControl && WiFi.status()!=WL_CONNECTED)||millis()-receivedAt>3500)){
        if(!usbControl)ws.disconnect();
        usbControl=false;networkEvent(WStype_DISCONNECTED,nullptr,0);
    }
    radioTick();inputs();
    static uint32_t sampleAt=0,saveAt=0,drawAt=0;
    if(now-sampleAt>=15){
        sampleAt=now;rawMv=analogReadMilliVolts(1);int v=fader.sample(constrain((rawMv-lowMv)*100.f/max(100,highMv-lowMv),0.f,100.f));
        if(v>=0){
            if(isVolume()){if(online){heldVolume=v;sentVolumeAt=now;action("volume",v);}}
            else if(page==PAINT){brightness=v;leds();saveAt=now;}
            else{speed=v;saveAt=now;}
            for(int i=0;i<14;i++)strip.setPixelColor(i,(i+0.5)*100<14*v?0x007078:0);strip.show();
        }
    }
    if(saveAt&&now-saveAt>1500){prefs.putInt("speed",speed);prefs.putInt("light",brightness);saveAt=0;}
    if(online && now-lastTelemetry>=350){
        lastTelemetry=now;JsonDocument j;j["op"]="beat";j["radio"]=lastRadio?1:0;j["joy"]=lastRadio?radio.joystick:0;j["jfw"]=radio.version;j["dfw"]=radio.firmware;
        j["mv"]=rawMv;j["low"]=lowMv;j["high"]=highMv;j["raw"]=fader.position;j["taken"]=fader.taken?1:0;j["target"]=fader.target;j["keys"]=keys;j["fw"]=dialVersion;sendFrame(j);
    }
    if(running){uint32_t elapsed=now-timerAt;timerAt=now;timerLeft=elapsed>=timerLeft?0:timerLeft-elapsed;if(!timerLeft)running=false;dirty=true;}
    if(dirty && now-drawAt>45){drawAt=now;draw();}delay(2);
}
