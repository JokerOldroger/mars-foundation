#include <initializer_list>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <unistd.h>
#include <fcntl.h>
#include "esp_now.h"
#include "esp_wifi.h"
#include "esp_mac.h"
#include "esp_random.h"
#include "esp_timer.h"
#include "nvs_flash.h"
#include "nvs.h"
#include "driver/gpio.h"
#include "ChainJoystick/ChainJoystick.hpp"
#include "cJSON.h"
#include "Radio.h"

static uint8_t peer[6], key[16], own[6];
static nvs_handle_t nv;
static QueueHandle_t inbox;
static bool paired;
static const char* version="0.1.0";
static void receive(const esp_now_recv_info_t* src,const uint8_t* data,int size) {
    if (size!=sizeof(RadioFrame) || memcmp(src->src_addr,peer,6)) return;
    RadioFrame f; memcpy(&f,data,size);
    if(f.kind==1 && f.protocol==1 && f.magic==RadioFrame{}.magic) xQueueOverwrite(inbox,&f);
}
static void usb() {
    static char line[512]; static size_t used=0;
    char c;
    while(read(STDIN_FILENO,&c,1)==1){
        if(c!='\n'){if(used<sizeof(line)-1) line[used++]=c;continue;}
        line[used]=0; used=0;
        auto doc=cJSON_Parse(line); if(!doc) continue;
        auto value=[&](const char* name){auto s=cJSON_GetStringValue(cJSON_GetObjectItem(doc,name));return s?s:"";};
        if(!strcmp(value("op"),"hello"))
            printf("{\"device\":\"DualKey\",\"fw\":\"%s\",\"proto\":1,\"mac\":\"%02X%02X%02X%02X%02X%02X\"}\n",version,own[0],own[1],own[2],own[3],own[4],own[5]);
        if(!strcmp(value("op"),"pair") && decodeHex(value("peer"),peer,6) && decodeHex(value("radio"),key,16)){
            uint8_t blob[22]; memcpy(blob,peer,6);memcpy(blob+6,key,16);
            ESP_ERROR_CHECK(nvs_set_blob(nv,"pair",blob,sizeof(blob))); ESP_ERROR_CHECK(nvs_commit(nv));
            puts("{\"status\":\"saved\"}");fflush(stdout);vTaskDelay(pdMS_TO_TICKS(150));esp_restart();
        }
        cJSON_Delete(doc);fflush(stdout);
    }
}
extern "C" void app_main(){
    ESP_ERROR_CHECK(nvs_flash_init()); ESP_ERROR_CHECK(nvs_open("console",NVS_READWRITE,&nv));
    ESP_ERROR_CHECK(esp_netif_init()); ESP_ERROR_CHECK(esp_event_loop_create_default());
    wifi_init_config_t init=WIFI_INIT_CONFIG_DEFAULT(); ESP_ERROR_CHECK(esp_wifi_init(&init));
    ESP_ERROR_CHECK(esp_wifi_set_mode(WIFI_MODE_STA)); ESP_ERROR_CHECK(esp_wifi_start());
    esp_wifi_set_ps(WIFI_PS_NONE); esp_read_mac(own,ESP_MAC_WIFI_STA); ESP_ERROR_CHECK(esp_now_init());
    inbox=xQueueCreate(1,sizeof(RadioFrame));esp_now_register_recv_cb(receive);
    uint8_t blob[22];size_t len=sizeof(blob);
    if(nvs_get_blob(nv,"pair",blob,&len)==ESP_OK && len==sizeof(blob)){
        memcpy(peer,blob,6);memcpy(key,blob+6,16);
        esp_now_peer_info_t p{};memcpy(p.peer_addr,peer,6);memcpy(p.lmk,key,16);p.encrypt=true;
        ESP_ERROR_CHECK(esp_now_add_peer(&p));paired=true;
    }
    gpio_config_t buttons{};buttons.pin_bit_mask=(1ULL<<0)|(1ULL<<17);buttons.mode=GPIO_MODE_INPUT;buttons.pull_up_en=GPIO_PULLUP_ENABLE;gpio_config(&buttons);
    fcntl(STDIN_FILENO,F_SETFL,O_NONBLOCK);
    ChainJoystick left,right;
    left.begin(UART_NUM_2,115200,6,5);right.begin(UART_NUM_1,115200,48,47);
    ChainJoystick* joy=nullptr;
    RadioFrame out;out.kind=2;out.boot=esp_random();
    int64_t lastSeen=-10000,lastHop=0,lastScan=-3000;
    int channel=0; uint8_t rawPrior=0,stable=0;
    while(true){
        usb(); int64_t now=esp_timer_get_time()/1000;
        RadioFrame beacon;
        if(xQueueReceive(inbox,&beacon,0)){out.session=beacon.session;lastSeen=now;}
        if(now-lastSeen>700 && now-lastHop>180){
            channel=channel%13+1;esp_wifi_set_channel(channel,WIFI_SECOND_CHAN_NONE);lastHop=now;
        }
        if(!joy && now-lastScan>2000){
            lastScan=now;
            for(auto bus : {&left,&right}){
                chain_device_type_t type{};
                if(bus->getDeviceType(1,&type,20)==CHAIN_OK && type==CHAIN_JOYSTICK_TYPE_CODE){
                    joy=bus;out.version=0;joy->getFirmwareVersion(1,&out.version,20);break;
                }
            }
        }
        out.x=out.y=0; uint8_t z=0;
        if(joy && (joy->getJoystickMappedInt8Value(1,&out.x,&out.y,20)!=CHAIN_OK || joy->getJoystickButtonStatus(1,&z,20)!=CHAIN_OK)) joy=nullptr;
        out.joystick=joy!=nullptr;
        uint8_t raw=(!gpio_get_level(GPIO_NUM_0))|((!gpio_get_level(GPIO_NUM_17))<<1)|((z!=0)<<2);
        if(raw==rawPrior)stable=raw;
        rawPrior=raw;out.keys=stable;
        if(paired && now-lastSeen<700){out.seq++;esp_now_send(peer,(uint8_t*)&out,sizeof(out));}
        vTaskDelay(pdMS_TO_TICKS(18));
    }
}


