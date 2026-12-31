'use strict';
const scenery = (() => {
  let mode='idle', since=0, draw=()=>{};
  const reduced=matchMedia('(prefers-reduced-motion: reduce)');
  const files=['mountains','clouds','tiles','bergschaf-laufanimation-f','bergschaf-grasend-f','bergschaf-bocksprung-f'];
  const ready=Promise.all(files.map(async name=>{
    const img=new Image(); img.src='assets/'+name+'.png';await img.decode();return img;
  })).then(([mountains,clouds,tiles,walk,graze,jump])=>{
    const canvas=document.querySelector('#scene'), ctx=canvas.getContext('2d');
    ctx.imageSmoothingEnabled=false;
    // Apply a limited color palette to the original transparent layers at runtime.
    function palette(img,map) {
      const c=document.createElement('canvas');c.width=img.width;c.height=img.height;
      const g=c.getContext('2d');g.drawImage(img,0,0);
      const data=g.getImageData(0,0,c.width,c.height), d=data.data;
      for(let i=0;i<d.length;i+=4)if(d[i+3]){
        let rgb=map((d[i]*.3+d[i+1]*.6+d[i+2]*.1),i/4%img.width,Math.floor(i/4/img.width));
        if(rgb!==undefined){d[i]=rgb>>16&255;d[i+1]=rgb>>8&255;d[i+2]=rgb&255}
      }
      g.putImageData(data,0,0);return c;
    }
    const sky=ctx.createLinearGradient(0,0,0,119);sky.addColorStop(0,'#a2e7db');sky.addColorStop(.7,'#d3f4e5');sky.addColorStop(1,'#ffedb4');
    const snow=palette(mountains,(v,x,y)=>y<94+Math.sin(x/4)*4&&v>65?0xfff9e7:v>104?0x82c3d9:v>74?0x5399c9:0x3878ad);
    const ridge=palette(mountains,v=>v>100?0x49a897:v>74?0x258786:0x1c637a);
    const nightSky=ctx.createLinearGradient(0,0,0,110);
    nightSky.addColorStop(0,'#101333');nightSky.addColorStop(.58,'#39407f');nightSky.addColorStop(1,'#ea8294');
    const peaks=palette(mountains,(v,x,y)=>y<94+Math.sin(x/4)*4&&v>65?0xafc8fc:v>104?0x676cbb:v>74?0x4b4d93:0x343570);
    const hills=palette(mountains,v=>v>100?0x33547c:v>74?0x294063:0x192e54);
    const haze=palette(clouds,v=>v>235?0x5b5d9b:0x48487f);
    function moonlight(){
      ctx.fillStyle='#d8e4ff';
      for(let i=0;i<83;i++){
        const x=(i*157+32)%457,y=(i*i*123+7*i+4)%68;
        if(x<194&&y<59)continue;
        ctx.fillRect(x,y,1,1);
        if(i%9===0){ctx.fillRect(x-1,y,3,1);ctx.fillRect(x,y-1,1,3)}
      }
      ctx.fillStyle='#ffdf86';
      for(let y=-11;y<=11;y++)for(let x=-11;x<=11;x++)
        if(x*x+y*y<=117&&(x-5)**2+(y+4)**2>98)ctx.fillRect(347+x,20+y,1,1);
    }
    const mist=palette(clouds,v=>v>235?0xfffbe9:0xe2f6e6);
    const goats=[walk,graze,jump].map(img=>palette(img,v=>v<152?0x11162b:v<186?0x38344c:v<205?0xb59374:v<230?0xebd5b1:0xfffdf0));
    // Bake the foreground once. Follow the contours of the mountain art, with
    // a level clearing under the goat so every animation lands on the grass.
    const meadow=document.createElement('canvas');
    meadow.width=canvas.width;meadow.height=canvas.height;
    const land=meadow.getContext('2d');land.imageSmoothingEnabled=false;
    const rocks=palette(mountains,v=>v>100?0x788582:v>72?0x485b63:0x263e4c);
    const pasture=palette(mountains,v=>v>100?0xbad34e:v>72?0x8bbc41:0x5ca344);
    const shoots=palette(tiles,v=>v>130?0xe5ec70:v>91?0x95c23b:0x508932);
    const petals=palette(tiles,v=>v>120?0xffc238:0xfffbe6);
    const edge=x=>Math.round(111+3*Math.sin(x*.05)-27/(1+Math.exp((284-x)/16))+
      (x<334?1.5*Math.sin(x*.12):2*Math.cos((x-362)*.071)));
    const soil=land.createLinearGradient(0,84,0,119);
    soil.addColorStop(0,'#c7df50');soil.addColorStop(.46,'#8dbe3e');soil.addColorStop(1,'#408841');
    for(let x=0;x<460;x++){
      const y=edge(x);
      land.fillStyle=soil;land.fillRect(x,y,1,119-y);
      land.drawImage(pasture,(x+43)%270,110,1,40,x,y+4,1,32);
      land.fillStyle='#e1e963';land.fillRect(x,y,1,2);
    }
    // Broken outcrops below the meadow, using the same stone as the far ridge.
    for(const [x,y,w,h] of [[-15,114,66,22],[246,111,67,22],[290,98,113,36],[381,108,70,20],[422,96,82,38]]){
      land.drawImage(rocks,27,80,142,73,x,y,w,h);
    }
    // Small groups of Kenney leaves and blossoms along the trail.
    for(const [x,w] of [[7,14],[15,8],[32,9],[63,5],[83,10],[89,7],[125,6],[160,9],[188,6],
      [201,12],[209,7],[230,5],[253,12],[260,9],[279,6],[298,10],[320,14],[329,8],[385,6],[417,10],[435,9],[443,16],[453,10]]){
      const y=edge(x);
      land.drawImage(shoots,73,114,16,12,x,y-Math.round(w*.6),w,Math.round(w*.76));
    }
    for(const [x,y,w] of [[17,109,5],[27,113,4],[91,105,4],[168,111,4],[209,108,5],[218,109,3],
      [253,105,5],[261,101,4],[289,98,4],[308,87,5],[314,89,3],[327,79,5],[384,87,4],[429,81,4],[446,84,5]]){
      land.drawImage(shoots,90,108,18,18,x-1,y+2,w+2,w+3);
      land.drawImage(petals,201,130,12,12,x,y,w,w);
    }
    // Separate the pole from the cloth so it stays slender and still in the wind.
    const pole=palette(tiles,v=>v>180?0xffdf68:v>112?0xb97942:0x382a36);
    const cloth=palette(tiles,v=>v>136?0xff5327:v>95?0xe72e16:0xa8211a);
    land.drawImage(pole,198,102,6,6,401,29,3,57);
    land.drawImage(pole,198,90,6,5,400,26,5,5);
    function waveFlag(t){
      for(let col=0;col<30;col++){
        const phase=col*.195-t*3.3;
        const wave=Math.round(-Math.sin(phase)*(1.5+col*.08)+1.5*Math.sin(-t*3.3));
        const sx=204+Math.floor(col*12/30);
        ctx.drawImage(cloth,sx,93,1,10,404+col,31+wave,1,17);
      }
    }
    const lawn=palette(meadow,(v,x,y)=>x>=399&&x<=405&&y<84?undefined:v>195?0x83d2ad:v>158?0x399886:v>115?0x287677:v>81?0x245772:0x192e50);
    draw=()=>{
      const time=reduced.matches?0:performance.now()/1000;
      const night=document.documentElement.classList.contains('night');
      ctx.fillStyle=night?nightSky:sky;ctx.fillRect(0,0,460,119);
      if(night)moonlight();
      const cloud=night?haze:mist,high=night?peaks:snow,low=night?hills:ridge;
      const breeze=Math.round(Math.sin(time*.12)*7);
      ctx.drawImage(cloud,0,0,270,82,188+breeze,5,115,37);
      ctx.drawImage(cloud,0,0,270,82,382+breeze,0,175,50);
      ctx.drawImage(cloud,30,0,173,47,-48+breeze,65,134,25);
      ctx.drawImage(high,142,-65,325,207);
      ctx.drawImage(high,-178,0,325,165);
      ctx.drawImage(high,350,-10,270,166);
      ctx.drawImage(low,0,29,270,105);ctx.drawImage(low,269,29,270,105);
      ctx.drawImage(night?lawn:meadow,0,0);
      waveFlag(time);
      const jumping=mode==='saved' && performance.now()-since<780&&!reduced.matches;
      const grazing=mode==='clean'&&!reduced.matches&&time%10<4;
      const moving=mode==='working'&&!reduced.matches;
      const frame=jumping?Math.floor((performance.now()-since)/195)%4:moving?Math.floor(time*7)%4:grazing?Math.floor(time*3)%4:0;
      const height=jumping?Math.round(17*Math.sin((performance.now()-since)/780*Math.PI)):0;
      ctx.drawImage(goats[jumping?2:grazing?1:0],frame*63,126,63,63,331,37-height,63,63);
    };
    draw();setInterval(()=>{if(!document.hidden&&!reduced.matches) draw()},120);
  });
  return {ready,redraw(){draw()},set(s){if(s!==mode){mode=s;since=performance.now();draw()}}};
})();
