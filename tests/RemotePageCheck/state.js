// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

// A made-up station state for check.js: the shape RemoteStateBuilder sends, with fictional stations.
const steps = [
 {index:0,mine:false,who:"JA1XYZ",time:"21:58:15",message:"CQ JA1XYZ PM95",status:"Heard",look:"done",canJump:false},
 {index:1,mine:true,who:"You",time:"21:58:30",message:"JA1XYZ W7LIT DN40",status:"Sent",look:"done",canJump:false},
 {index:2,mine:false,who:"JA1XYZ",time:"21:58:45",message:"W7LIT JA1XYZ -14",status:"Heard",look:"done",canJump:false},
 {index:3,mine:true,who:"You",time:"",message:"JA1XYZ W7LIT R-09",status:"Sending now",look:"sending",canJump:false},
 {index:4,mine:false,who:"JA1XYZ",time:"",message:"W7LIT JA1XYZ RR73",status:"Next",look:"upcoming",canJump:false}];
const st = (call,where,need,doing,db,chance,reason,heard,worked,calling)=>({call,where,need,doing,db,button:"Call",hearsYou:"",chance,lastHeard:heard,lastWorked:worked,chanceReason:reason,calling:calling||""});
const ctl=(key,group,label,kind,value,shown,options,hint)=>({key,group,label,kind,value,shown,options:options||[],hint:hint||""});
const onoff=[{label:"Off",value:0},{label:"On",value:1}];
window.MOCK = {
 myCall:"W7LIT",frequency:"14.074 · 20m FT8",utc:"21:59:07",radioOk:true,radio:"FT-710 on COM3",health:"Clock +0.1 s · Decoder ok",
 transmitting:false,onAir:null,callingCq:false,cqListening:false,fault:null,quiet:null,quietGo:null,hunt:null,control:"you",
 contact:{caption:"In contact",call:"JA1XYZ",need:"New country",subline:"Japan · Tokyo · 8,140 km",sent:"-09",received:"-14",active:true,canLogNow:false,steps},
 macros:[],conversation:[],
 callers:[{call:"K4ABC",place:"Georgia, USA",need:"",line:"-12 dB",button:"Answer next",command:"answerAfter",queued:false,note:""}],
 line:[st("ZL2AB","New Zealand","New country","Calling CQ","-18","Good","hears you","15 s ago","Never","3 calling"),
       st("EA8TL","Canary Is.","","Calling CQ","-7","Good","","30 s ago","2025-03-02 · 20 m"),
       st("VK3MO","Australia","New on band","Calling CQ","-21","Fair","busy","45 s ago","Never","1 calling"),
       st("KH6LC","Hawaii","","Calling CQ","-11","Good","","15 s ago","Never"),
       st("9M2TO","West Malaysia","New country","Calling CQ","-19","Fair","","1 min ago","Never")],
 band:"20m",mode:"FT8",bands:["160m","80m","60m","40m","30m","20m","17m","15m","12m","10m","6m"].map(b=>({key:b,name:b.replace("m"," m")})),canChangeBand:true,modes:["FT8","FT4","PSK31","PSK63","RTTY","WSPR"],
 slotLabel:"Receiving",slotIntoMs:6200,slotLengthMs:15000,
 offset:"1,520 Hz · clear",offsetHz:1520,offsetAuto:true,power:{watts:20,maxWatts:100,canChange:true},
 radioTab:{tuneText:"Tune",canTune:true,tuning:false,canChange:true,
   meters:{live:false,caption:"",watts:"24 W",wattsBar:.24,alc:"High",alcBar:.8,alcHigh:true,swr:"1.1",swrBar:.05,swrLevel:"",tip:"ALC 80% on the last transmission: the audio is overdriving the radio. Costas lowered its audio level to -30.0 dB for the next transmission."},
   controls:[ctl("tuner","tx","Antenna tuner","choice",1,"On",onoff),
     ctl("af","receive","AF gain","level",15,"15%",[],"The radio's speaker volume."),
     ctl("rf","receive","RF gain","level",69,"69%",[],"Leave at 100% unless a very strong band needs it turned down."),
     ctl("pre","receive","Preamp","choice",0,"Off",[{label:"Off",value:0},{label:"Amp 1",value:1},{label:"Amp 2",value:2}],"Off is usually best on 40 m and below; a preamp helps on 15 m and up."),
     ctl("att","receive","Attenuator","choice",0,"Off",onoff,""),
     ctl("agc","receive","AGC","choice",2,"Slow",[{label:"Fast",value:0},{label:"Mid",value:1},{label:"Slow",value:2}],""),
     ctl("nb","noise","Noise blanker","choice",0,"Off",onoff,"Off for FT8 unless there is pulse noise."),
     ctl("nr","noise","Noise reduction","choice",0,"Off",onoff,"Keep off for digital modes.")]},
 meter:"ALC 80%",meterTip:"ALC 80% on the last transmission: the audio is overdriving the radio. Costas lowered its audio level to -30.0 dB for the next transmission.",meterCritical:false,services:"",
 summary:{title:"20m right now",stationsHeard:"64",countries:"21",callingCq:"18",youNeed:"3",caption:"Busy band, mostly Asia and Oceania."},
 showRepeats:true,
 repeats:[st("K7ABC","Utah, USA","","Calling CQ","-3","Good","","15 s ago","2026-12-01 · 20 m")],
 watching:[{call:"3Y0K",where:"Bouvet",need:"New country",reason:"In a contact with LU1XX",callWhenFree:false,button:"Call"}],
 signal:{title:"Hearing you",headline:"38 stations heard you in the last 15 minutes",source:"PSK Reporter",farthest:"VK2DX · 13,210 km",best:"+4 dB",neighbours:"Neighbours within 300 km average 31.",heard:38,
   reports:[{call:"VK2DX",where:"Australia",db:"-17",age:"2 min ago"},{call:"G4ABC",where:"England",db:"-12",age:"4 min ago"}],
   history:[12,18,22,30,26,34,38,35,40,31,28,38].map((n,i)=>({startUtc:new Date(Date.now()-(11-i)*300000).toISOString(),stations:n,isCurrent:i===11}))},
 tonightTitle:"Worked this session · 4",
 tonight:[{call:"EA8TL",place:"Canary Is.",band:"20m FT8",need:"",time:"21:41"},{call:"VK3MO",place:"Australia",band:"20m FT8",need:"New on band",time:"21:32"},{call:"JA2AA",place:"Japan",band:"20m FT8",need:"",time:"21:20"},{call:"KL7XX",place:"Alaska",band:"20m FT8",need:"",time:"21:02"}],
 pinned:[],autoCall:false,canAutoCall:true,
 logged:null,notices:[],profile:null,details:null,wspr:null,
 decodes:[
 {utc:"215845",db:"-14",dt:"0.2",hz:"1210",message:"W7LIT JA1XYZ -14",country:"Japan",kind:"me",sender:"JA1XYZ"},
 {utc:"215845",db:"-18",dt:"0.1",hz:"640",message:"CQ ZL2AB RF70",country:"New Zealand",kind:"cq",sender:"ZL2AB",need:"New country",needed:true},
 {utc:"215845",db:"-7",dt:"0.0",hz:"2010",message:"CQ DX EA8TL IL18",country:"Canary Is.",kind:"cq",sender:"EA8TL"},
 {utc:"215845",db:"-12",dt:"0.3",hz:"1880",message:"W7LIT K4ABC EM73",country:"United States",kind:"me",sender:"K4ABC"},
 {utc:"215830",db:"-21",dt:"0.4",hz:"1010",message:"CQ VK3MO QF22",country:"Australia",kind:"cq",sender:"VK3MO",need:"New on band",needed:true},
 {utc:"215830",db:"-9",dt:"0.1",hz:"1450",message:"K1ABC JA2XX R-11",country:"Japan",kind:"",sender:"JA2XX"},
 {utc:"215830",db:"-15",dt:"0.2",hz:"2300",message:"CQ KH6LC BL11",country:"Hawaii",kind:"cq",sender:"KH6LC"}]};
