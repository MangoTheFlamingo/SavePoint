'use strict';
const themeKey='savepoint.night';
document.documentElement.classList.toggle('night',localStorage.getItem(themeKey)==='on');
function themeButton(){
 const night=document.documentElement.classList.contains('night');
 const b=add('Dark mode',()=>{
   document.documentElement.classList.toggle('night',!night);
   localStorage.setItem(themeKey,night?'off':'on');
   scenery.redraw();settings();$('#night').focus();
 },night?'On':'Off');
 b.id='night';b.setAttribute('role','switch');b.setAttribute('aria-checked',String(night));
}
async function backpack(){
 show('Backpack');
 const result=await request('backpack');if(!result||!dialog.open)return;
 const groups=new Map();
 for(const item of result.items){
   if(!groups.has(item.group))groups.set(item.group,[]);
   groups.get(item.group).push(item);
 }
 const n=sum(state.parts);
 const heading=text('div','','packIntro');
 heading.innerHTML='<div>'+icon('pack')+'</div><section><strong>'+(n?words(n,'change')+' to put away':'All packed up')+'</strong><small>Keep work here while you switch versions. Only on this computer.</small></section>';
 if(pending())add('Finish choosing changes',conflicts,'',true);
 else if(n){
   const field=text('input','');field.id='packName';field.maxLength=100;field.placeholder='Name these changes';field.value=$('#message').value.slice(0,100);
   const projects=state.parts.filter(p=>p.files.length).map(p=>p.name).join(', ');
   const put=()=>{
     const name=field.value.trim();
     if(!name){field.focus();return}
     request('pack',name);
   };
   const button=add('Put changes away',put,'All projects',true);button.id='packNow';
   field.oninput=()=>button.disabled=!field.value.trim();field.oninput();
   field.onkeydown=e=>{if(e.key==='Enter')put()};
   text('small','Includes new files and unchecked edits in '+projects+'. Ignored files stay on disk.');
 }
 text('h4','In your backpack · '+groups.size);
 if(!groups.size)text('p','Nothing tucked away yet.','muted');
 for(const entries of groups.values()){
   const item=entries[0];
   const open=()=>{
     show('Backpack');
     text('p',item.name,'restoreTitle');
     text('p',item.date.slice(0,16),'muted');
     for(const e of entries)text('p',(e.id||state.name)+' · '+e.branch);
     if(item.total>entries.length)text('p','Part of this set has already been restored or belongs to a project that isn’t loaded. Only the projects listed here will be affected.');
     text('p','Bring these edits into your current versions. Restored entries leave your Backpack. If files disagree, a backup stays here.','muted');
     add('Take changes back',()=>request('unpack',JSON.stringify(entries)),'',true).id='unpackNow';
     if(entries.length>1&&entries.some(e=>state.parts.find(p=>p.id===e.id)?.files.length)){
       for(const e of entries){
         const part=state.parts.find(p=>p.id===e.id);
         if(part&&!part.files.length)add('Restore only '+(part.id||part.name),()=>request('unpack',JSON.stringify([e])));
       }
     }
     add('Remove from Backpack…',()=>{
       show('Remove these changes?');text('p',item.name,'restoreTitle');
       text('p','This permanently drops the Backpack copies for '+entries.map(e=>e.id||state.name).join(', ')+'. Files already on disk will stay as they are.');
       add('Keep in Backpack',open,'',true);
       add('Remove permanently',()=>request('discardPack',JSON.stringify(entries))).className='danger';
     });
     add('‹ Back to Backpack',backpack);
   };
   const row=add(item.name,open,item.date.slice(0,16));row.className='pocket';
   row.querySelector('span').insertAdjacentHTML('beforeend','<small>'+esc(entries.map(e=>e.id||state.name).join(' · '))+'</small>');
   row.disabled=!!pending();
 }
}
async function linkedProjects(){
 show('Linked projects');
 const r=await request('links');if(!r||!dialog.open)return;
 text('p','Each linked project has its own saves. SAVEPOINT records the versions your project uses.');
 let dirty=false;
 for(const item of r.items){
   const p=state.parts.find(p=>p.id===item.id);
   const row=text('div','','linkedRow');
   row.innerHTML=cart(state.parts.indexOf(p))+'<div><strong>'+esc(p.id)+'</strong><small>'+esc(p.missing?'Download needed':(p.branch||'Pinned to a save')+(p.files.length?' · '+words(p.files.length,'change'):'')+' · '+(!p.linked?'No remote':item.shared?'Shared':'Needs sharing'))+'</small></div>';
   if(!p.missing){
     if(!item.shared)dirty=true;
     const b=p.branch?add('Versions',()=>versions(p.id)):add('Prepare to edit',()=>{
       show('Prepare '+p.name+'?');
       text('p','Create a local version at this save and keep your edits. The shared project stays as it is.');
       add('Prepare to edit',()=>request('prepare',p.head,p.id),'',true);
       add('Cancel',linkedProjects);
     });
     row.append(b);
   }
 }
 text('small','Sharing status uses the last known remote branches. Share checks again online.');
 if(dirty)add('Review sharing',share,'Linked saves go first',true);
 add('Load linked versions',()=>{
   show('Load linked versions?');
   text('p','Download missing projects and use the linked saves recorded here, including nested projects. Save any linked edits first.');
   add('Load linked versions',()=>request('loadLinks'),'',true);
   add('Cancel',linkedProjects);
 });
}
async function ignoreFile(p,path,back,draft){
 const result=await request('tracked',path,p.id);if(!result||!dialog.open)return;
 show('Ignore this file?');text('p',path,'restoreTitle');
 text('p','Add an exact rule to '+(p.id?p.id+'/':'')+'.gitignore. Your copy stays on this computer.');
 if(result.tracked)text('p','Git already tracks this file. Stopping tracking marks it for removal from the project. After you save and share, teammates may lose their copies when they update.','warning');
 text('p','Review the changes before saving.','muted');
 add(result.tracked?'Stop tracking and ignore':'Ignore file',async()=>{
   const all=draft?.size===sum(state.parts);
   const applied=await request('ignore',JSON.stringify({path,tracked:result.tracked}),p.id);
   if(applied&&draft){
     selection=all?null:draft;
     render();
   }
 },'',true).id='confirmIgnore';
 add('Cancel',back);
}
async function fileBrowser(id=''){
 show('File time machine');
 const p=state.parts.find(p=>p.id===id);
 partPicker(id,fileBrowser);
 const field=text('input','');field.id='findFile';field.placeholder='Find a saved file…';field.setAttribute('aria-label','Find a saved file');
 const list=text('div','','browseList');
 const r=await request('fileNames','',id);if(!r||!dialog.open)return;
 const display=()=>{
   const term=field.value.toLowerCase();
   const matches=r.files.filter(path=>path.toLowerCase().includes(term));
   list.replaceChildren();
   for(const path of matches.slice(0,100)){
     const b=add(path,()=>timeMachine(id,path,()=>fileBrowser(id)),'History ›');list.append(b);
     b.oncontextmenu=e=>{e.preventDefault();ignoreFile(p,path,()=>fileBrowser(id))};
   }
   if(matches.length>100||!matches.length)list.append(text('small',matches.length?'Showing the first 100. Type more to narrow the list.':'No saved files match. Deleted files are in Save history.'));
 };
 field.oninput=display;display();field.focus();
 add('‹ Save history',()=>historyPanel(id));
}
function timeMachine(id,path,back,offset=0){
 historyPanel(id,offset,'',{path,back});
}
