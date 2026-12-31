// Assemble DiceBear's CC0 Pixel Art pieces offline. Keep seeds stable across builds.
import { createAvatar } from '@dicebear/core';
import * as pixel from '@dicebear/pixel-art';
import { mkdirSync, writeFileSync } from 'node:fs';
const folder = new URL('../../ui/assets/portraits/', import.meta.url);
mkdirSync(folder,{recursive:true});
const backgrounds=['ffd760','9fe1d4','ffc3a3','b7c5ff','f7b7c5','bde38f','b3ddff','ffdc8c'];
const portraits=new Set();
for(let i=1;i<=72;i++){
  const svg=createAvatar(pixel,{
    seed:'savepoint-trail-'+i,backgroundColor:[backgrounds[(i-1)%backgrounds.length]],
    radius:0, size:96,hatProbability:18,glassesProbability:22
  }).toString();
  if(portraits.has(svg)||/<script|<image|href=/i.test(svg))throw new Error('Unexpected portrait '+i);
  portraits.add(svg);
  writeFileSync(new URL(i+'.svg',folder),svg);
}
console.log('Bundled '+portraits.size+' local portraits.');
