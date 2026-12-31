'use strict';
async function historyPanel(id='',offset=0,focus='',timeline=null){
 const part=state.parts.find(p=>p.id===id);
 show(timeline?'File time machine':'Save history');dialog.className='historyDialog';
 const layout=text('div','','historyLayout');
 const rail=document.createElement('div'),view=document.createElement('div');
 rail.className='saveRail';view.className='saveView';layout.append(rail,view);
 if(timeline)action(rail,'‹ Back',timeline.back,'timeBack');
 else{
   partPicker(id,next=>historyPanel(next));
   const select=panel.querySelector('select');select.setAttribute('aria-label','Project history');rail.append(select);
   action(rail,'File time machine',()=>fileBrowser(id),'timeMachine');
 }
 const list=document.createElement('div');list.className='saveList';rail.append(list);
 const result=timeline?await request('timeline',JSON.stringify({path:timeline.path,skip:offset}),id):await request('history',String(offset),id);
 if(!result||!dialog.open)return;
 const items=result.items.slice(0,40);
 if(!items.length)view.innerHTML='<div class="emptyHistory">'+icon('flag')+'<b>No saves here yet.</b></div>';
 function action(target,label,fn,style=''){
    const b=document.createElement('button');b.className=style;b.textContent=label;b.onclick=fn;
    target.append(b);return b;
 }
 async function pick(item,b){
   for(const btn of list.children)btn.classList.toggle('current',btn===b);
   view.innerHTML='<small>Opening save…</small>';
   const result=await request('details',item.commit,id);
   if(!result||!dialog.open)return;
   const {detail,local}=result;
   const payload=(path='',action='revert')=>JSON.stringify({commit:item.commit,head:part.head,path,action});
   const title=item.subject||'Untitled save';
   const back=()=>historyPanel(id,offset,item.commit,timeline);
   function undo(){
     show(local?'Remove your latest save?':'Undo this save?');
     text('p',title,'restoreTitle');
     if(local){
       text('p','This save will disappear from the current version. Keep the files to continue working on them.');
       if(detail.parents.length>1)text('p','This returns to the version before the merge.','muted');
       add('Keep changes',()=>request('undo',payload('','keep'),id),'Remove save only',true).id='keepChanges';
       add('Discard saved changes…',()=>{
         show('Discard saved changes?');
         text('p',title,'restoreTitle');
         text('p','Remove this save and return its files to their previous state? Files added in this save will be removed.');
         add('Go back',undo,'',true);
         add('Remove save and discard changes',()=>request('undo',payload('','discard'),id)).className='danger';
       });
     }else{
       text('p','Create a new local save that reverses these changes. The original and later saves stay in history.');
       if(detail.parents.length>1)text('p','This reverses the changes introduced by the merge.','muted');
       add('Undo save',()=>request('undo',payload(),id),'',true);
     }
     add('Cancel',back);
   }
   function restore(file){
     show('Restore this file?');
     text('p',file.path,'restoreTitle');
     text('p',file.kind==='Deleted'?'Recover the copy from just before this save deleted it.':'Bring back the version from “'+title+'”.');
     text('p','This changes one file on disk. Review it before saving. Local edits are protected.','muted');
     add('Restore file',()=>request('restore',payload(file.path),id),'',true).id='confirmRestore';
     add('Cancel',back);
   }
   async function inspect(file){
     const r=await request('historicalDiff',payload(file.path),id);if(!r||!dialog.open)return;
     view.replaceChildren();
     const header=document.createElement('div');header.className='diffNav';view.append(header);
     if(timeline)action(header,'View save',summary);
     else action(header,'‹ All changes',summary);
     if(!timeline&&!file.link)action(header,'Time machine',()=>timeMachine(id,file.path,back));
     if(timeline&&!file.link&&file.kind!=='Deleted'&&file.path===timeline.path&&!file.path.endsWith('.gitignore')&&file.path!=='.gitmodules')
       action(header,'Ignore…',()=>ignoreFile(part,file.path,back));
     if(file.canRestore)action(header,file.kind==='Deleted'?'Recover file':'Restore file',()=>restore(file),'action restoreFile');
     view.insertAdjacentHTML('beforeend','<strong class="diffPath">'+esc(file.previous?file.previous+' → '+file.path:file.path)+'</strong>');
     const patch=document.createElement('pre');patch.className='historyDiff';
     const lines=(r.text||'No text to preview.').split('\n');
     const first=lines.findIndex(s=>s.startsWith('@@'));
     const body=first<0?lines:lines.slice(first);
     if(body.some(s=>s.startsWith('Binary files '))){
       patch.textContent='Binary file · No text preview';
     }else{
       for(const line of body){
         const span=document.createElement('span');
         span.className=line.startsWith('@@')?'hunk':line.startsWith('+')?'add':line.startsWith('-')?'del':'';
         span.textContent=line+'\n';patch.append(span);
       }
     }
     view.append(patch);
     if(file.link){
       const child=state.parts.find(p=>!p.missing&&p.id===(id?id+'/':'')+file.path);
       if(child)action(view,'Open '+child.name+' history',()=>historyPanel(child.id),'action');
     }
   }
   function summary(){
     view.innerHTML='<div class="saveIntro"><small>'+esc(item.date)+' · '+esc(item.author)+'</small><strong>'+esc(title)+'</strong></div>'+
       '<div class="saveCount">'+words(detail.files.length,'file')+' changed'+(detail.parents.length>1?' · Merge':'')+'</div>';
     const rows=document.createElement('div');rows.className='historyFiles';view.append(rows);
     for(const f of detail.files){
       const btn=action(rows,'',()=>inspect(f),'fileChange');
       btn.innerHTML='<i class="kind '+f.kind.split(' ')[0]+'">'+esc(f.kind)+'</i><span>'+esc(f.previous?f.previous+' → '+f.path:f.path)+'</span>'+icon('right');
     }
     const bottom=document.createElement('div');bottom.className='historyEnd';view.append(bottom);
     bottom.innerHTML='<small>'+ (local?'Latest local save':item.commit===part.head?'Current save':'Earlier save')+'</small>';
     if(timeline){action(bottom,'Back to file',back);return}
     if(local&&!id&&!pending())action(bottom,'Edit description',async()=>{
       const current=await request('description',item.commit);if(!current||!dialog.open)return;
       show('Edit last save');
       text('p','Only the description will change. Your files stay as they are.');
       const input=text('textarea','','mergeText');input.value=current.text;input.setAttribute('aria-label','Save description');
       const update=add('Update description',()=>request('renameSave',input.value,item.commit),'',true);
       input.oninput=()=>update.disabled=!input.value.trim()||input.value.trim()===current.text.trim();
       input.oninput();add('Cancel',back);input.focus();
     });
     action(bottom,'Undo save',undo,'undoSave').disabled=!!pending()||!part.branch;
     if(!part.branch)bottom.querySelector('small').textContent='Create a version to undo';
   }
   const match=timeline&&detail.files.find(f=>f.path===item.path);
   if(match)await inspect(match);else summary();
 }
 for(const item of items){
   const b=action(list,'',()=>pick(item,b),'point');
   b.innerHTML=icon('flag')+'<span><strong>'+esc(item.subject||'Untitled save')+'</strong><small>'+esc(item.date)+' · '+esc(item.author)+'</small></span>';
 }
 const more=timeline?result.items.length>40:items.length===40;
 if(offset||more){
   const page=document.createElement('div');page.className='savePager';rail.append(page);
   if(offset)action(page,'‹ Newer',()=>historyPanel(id,Math.max(0,offset-40),'',timeline));
   if(more)action(page,'Older ›',()=>historyPanel(id,offset+40,'',timeline));
 }
 if(items.length){
    const index=Math.max(0,items.findIndex(i=>i.commit===focus));
    const current=list.children[index];current.scrollIntoView({block:'nearest'});
    await pick(items[index],current);
 }
}

// Keep Git's automatic merges around each disputed block, including diff3 context.
function splitDraft(input,replay){
 const lines=input.replace(/\r\n?/g,'\n').match(/[^\n]*\n|[^\n]+$/g)||[];
 const pieces=[],blocks=[];
 let active=null,section='',plain='';
 for(const line of lines){
   if(!active&&/^<{7,}(?:\s|$)/.test(line)){
     pieces.push(plain);plain='';active={first:'',second:''};section='first';
   }else if(active&&/^\|{7,}(?:\s|$)/.test(line))section='base';
   else if(active&&/^={7,}\s*$/.test(line))section='second';
   else if(active&&/^>{7,}(?:\s|$)/.test(line)&&section==='second'){
     const mine=replay?active.second:active.first;
     const other=replay?active.first:active.second;
     const block={mine,other,value:mine};pieces.push(block);blocks.push(block);active=null;
   }else if(!active)plain+=line;
   else if(section!=='base')active[section]+=line;
 }
 if(active)return {blocks:[],pieces:[input]};
 pieces.push(plain);
 return {blocks,pieces};
}

function manualMerge(p,f,r){
 const {blocks,pieces}=splitDraft(r.draft,p.rebasing);
 let step=0,full=null;
 const assemble=()=>pieces.map(v=>typeof v==='string'?v:v.value).join('');
 function editor(){
   const block=blocks[step];
   show(block?'Edit by hand':'Review your file');dialog.className='comparison handDialog';
   const tools=text('div','','manualHead');
   tools.innerHTML='<strong>'+esc(f.path)+'</strong><small>'+(block?'Section '+(step+1)+' of '+blocks.length:'Full file')+'</small>';
   if(block){
     const cards=text('div','','sideBySide');
     for(const [label,content] of [['Mine',block.mine],[p.reverting?'Before this save':'Incoming',block.other]]){
       const card=document.createElement('section');
       const heading=document.createElement('div');heading.textContent=label;card.append(heading);
       const pre=document.createElement('pre');pre.textContent=content||'Empty section';card.append(pre);cards.append(card);
     }
   }
   const toolbar=text('div','','mergeTools');
   toolbar.innerHTML='<label for="mergeText">'+(block?'Your result':'Edit final text')+'</label>';
   const area=text('textarea','','mergeText');area.id='mergeText';area.spellcheck=false;
   area.value=block?block.value:full??assemble();
   if(!block)area.classList.add('fullFile');
   const error=text('div','','mergeError');error.id='editError';error.setAttribute('role','alert');
   area.oninput=()=>{error.textContent='';if(block)block.value=area.value;else full=area.value};
   if(block){
     for(const [label,content] of [['Mine',block.mine],['Both',block.mine+block.other],[p.reverting?'Before':'Incoming',block.other]]){
       const b=document.createElement('button');b.textContent=label;b.onclick=()=>{
         area.value=content;area.oninput();area.focus();
       };toolbar.append(b);
     }
   }
   const buttons=text('div','','mergeActions');
   function button(label,run,primary=false){
     const b=document.createElement('button');b.textContent=label;b.onclick=run;
     if(primary)b.className='action';buttons.append(b);
   }
   if(step>0&&block)button('‹ Previous',()=>{step--;editor()});
   else button('Cancel',()=>compare(p,f));
   if(block)button(step+1===blocks.length?'Review full file':'Next section ›',()=>{step++;editor()},true);
   else button('Apply my edit',()=>{
     if(/^(?:<{7,}|>{7,}|\|{7,}|={7,})(?:\s|$)/m.test(area.value)){
       error.textContent='Remove the remaining conflict markers first.';return;
     }
     request('resolve',JSON.stringify({path:f.path,side:'manual',stamp:r.stamp,content:area.value}),p.id);
   },true);
 }
 editor();
}
