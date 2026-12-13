// Optional ArkACT 1.2.0 output adapter. Consumes copied ShopObservation values only.
#pragma once
#include "match_intel.h"
#include <filesystem>
#include <fstream>
#include <chrono>
#include <cstdlib>
#include <sstream>

namespace quincoach {
inline std::string quote(const std::string& value) {
    std::string out="\"";
    for(unsigned char ch:value) {
        if(ch<32) return "null";
        if(ch=='"' || ch=='\\') out+='\\';
        out+=static_cast<char>(ch);
    }
    return out+'"';
}
inline std::string encode(const ark::stronghold::ShopObservation& x,long long at,bool partial) {
    std::ostringstream out,units,goods;
    out<<"{\"Source\":\"ArkACT\",\"Match\":\""<<x.session_id<<"\",\"At\":"<<at
       <<",\"Seat\":"<<x.player_index<<",\"Round\":"<<x.round;
    if(x.refresh_seq_available) out<<",\"Seq\":"<<x.refresh_seq;
    bool complete=x.owned_available;
    int total=0;
    for(auto& u:x.owned) {
        if(u.operator_name.empty() || u.count<1 || u.count>9) {complete=false;break;}
        for(int i=0;i<u.count;i++)
            units<<(total++?",":"")<<"{\"Name\":"<<quote(u.operator_name)<<"}";
    }
    if(complete) out<<",\"Units\":["<<units.str()<<"]";
    bool shop=x.goods_available && x.slot_ids_available;
    int count=0;
    for(auto& o:x.goods) {
        if(o.operator_name.empty()) {shop=false;break;}
        goods<<(count++?",":"")<<"{\"Slot\":"<<o.slot_id<<",\"Name\":"<<quote(o.operator_name)
             <<",\"Price\":"<<o.price<<",\"Frozen\":"<<(o.frozen?"true":"false")<<"}";
    }
    if(shop) out<<",\"Shop\":["<<goods.str()<<"]";
    if(x.gained_available) {
        int gained=0;
        for(auto& g:x.gained) if(g.count>0) gained+=g.count;
        out<<",\"Gained\":"<<gained;
    }
    if(partial || !complete || !shop) out<<",\"Partial\":true";
    out<<"}";
    return out.str();
}
inline void publish(const ark::stronghold::ShopObservation& x,bool partial) noexcept {
    try {
        namespace fs=std::filesystem;
        using namespace std::chrono;
#ifdef _WIN32
        const auto* home=_wgetenv(L"LOCALAPPDATA");
#else
        const auto* home=std::getenv("LOCALAPPDATA");
#endif
        if(!home || !x.session_id || x.round<1 || x.round>15) return;
        const auto root=fs::path(home)/"QuinCoach";
        const auto now=duration_cast<milliseconds>(system_clock::now().time_since_epoch()).count();
        static long long checked=0, written=0;
        static int seat=0;
        static std::string previous;
        if(now-checked>500) {
            checked=now;
            int current=0;
            std::ifstream(root/"seat.txt")>>current;
            seat=current;
        }
        if(seat<1 || seat>4 || x.player_index!=seat) return;
        // ArkACT's shelf-only observations may follow a preparation snapshot in
        // the very same batch. Preserve independently timestamped roster fields.
        using Observation=ark::stronghold::ShopObservation;
        static Observation roster;
        static long long roster_at=0;
        if(x.owned_available) {roster=x;roster_at=now;}
        Observation view=x;
        if(!x.owned_available && roster.session_id==x.session_id && roster.player_index==seat
            && roster.round==x.round && now-roster_at<900 && now>=roster_at) {
            view.owned_available=true;
            view.owned=roster.owned;
            if(!view.gained_available) {
                view.gained=roster.gained;
                view.gained_available=roster.gained_available;
            }
        }
        const auto body=encode(view,0,partial);
        if(body==previous && now-written<400) return;
        const auto tmp=root/"ark.tmp";
        std::ofstream f(tmp,std::ios::binary|std::ios::trunc);
        if(!f) return;
        f<<encode(view,now,partial);
        f.close();
        if(!f) return;
        fs::rename(tmp,root/"ark.json");
        previous=body;written=now;
    } catch(...) { /* The reader will expire the old file. */ }
}
}
