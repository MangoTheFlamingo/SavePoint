'use strict';
const portraits=72, perPage=18, profileKey='savepoint.profile.v1';
function readProfile(){
  try{
    const p=JSON.parse(localStorage.getItem(profileKey));
    if(p&&Number.isInteger(p.avatar)&&p.avatar>=0&&p.avatar<=portraits&&typeof p.name==='string')return p;
  }catch{}
  return {avatar:1,name:''};
}
function portrait(number){
  return number===0?'<span class="classicPortrait"></span>':'<img alt="" draggable="false" src="assets/portraits/'+number+'.svg">';
}
function displayProfile(){
  const profile=readProfile();
  $('#profile > span').textContent=profile.name||state.user||'Profile';
  $('#profile').title='Edit profile · '+$('#profile > span').textContent;
  if($('#avatar').dataset.number!==String(profile.avatar)){
    $('#avatar').innerHTML=portrait(profile.avatar);
    $('#avatar').dataset.number=profile.avatar;
  }
}
function editProfile(){
  const initial=readProfile();
  let choice=initial.avatar,page=Math.max(0,Math.floor((choice-1)/perPage));
  const pages=portraits/perPage;
  show('Your profile');dialog.className='profileDialog';
  panel.innerHTML=
    '<div class="player"><div id="playerPic"></div><label>Display name<input type="text" autocomplete="off" maxlength="40" id="playerName"></label></div>'+
    '<div class="portraitsHeading"><strong>Choose a portrait</strong><button id="roll">'+icon('dice')+'Random</button></div>'+
    '<div id="gallery" role="group" aria-label="Profile pictures"></div>'+
    '<div class="playerPages"><button id="previous" title="Previous portraits">'+icon('right')+'</button><span id="page"></span><button id="next" title="Next portraits">'+icon('right')+'</button></div>'+
    '<div class="profileBottom"><button id="classic">Original sprite</button><button class="action" id="applyProfile">Save profile</button></div>'+
    '<small id="profileNote">Only visible in SAVEPOINT. Your Git and GitHub names stay the same.</small>';
  const name=$('#playerName'),grid=$('#gallery');
  name.value=initial.name;name.placeholder=state.user||'Profile';
  function preview(){
    $('#playerPic').innerHTML=portrait(choice);
    for(const b of grid.children)b.setAttribute('aria-pressed',String(Number(b.value)===choice));
    $('#classic').setAttribute('aria-pressed',String(choice===0));
  }
  function turn(n){
    page=(n+pages)%pages;grid.replaceChildren();
    for(let i=1+page*perPage;i<=perPage*(page+1);i++){
      const b=document.createElement('button');
      b.value=i;b.setAttribute('aria-label','Portrait '+i);b.innerHTML=portrait(i);
      b.onclick=()=>{choice=i;preview()};
      grid.append(b);
    }
    $('#page').textContent=(page+1)+' / '+pages;
    preview();
  }
  $('#previous').onclick=()=>turn(page-1);
  $('#next').onclick=()=>turn(page+1);
  $('#roll').onclick=()=>{
    let next;
    do{next=1+Math.floor(Math.random()*portraits)}while(next===choice);
    choice=next;turn(Math.floor((choice-1)/perPage));
  };
  $('#classic').onclick=()=>{choice=0;preview()};
  $('#applyProfile').onclick=()=>{
    try{localStorage.setItem(profileKey,JSON.stringify({name:name.value.trim(),avatar:choice}))}
    catch{$('#profileNote').textContent='Unable to save your profile on this device.';return}
    displayProfile();dialog.close();status('Profile saved');
  };
  name.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)$('#applyProfile').click()};
  turn(page);
}
