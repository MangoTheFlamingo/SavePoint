'use strict';
let selection=null;
const keyOf=(id,path)=>JSON.stringify([id,path]);
function selectedFiles(){
 const picked=[];
 for(const p of state.parts)for(const f of p.files){
   if(selection===null||selection.has(keyOf(p.id,f.path)))picked.push({id:p.id,path:f.path});
 }
 return picked;
}
function review(focus='',scroll=0){
 if(pending())return conflicts();
 show('Choose files');dialog.className='pickerDialog';
 const parts=state.parts.filter(p=>p.files.length);
 const draft=new Set(selectedFiles().map(f=>keyOf(f.id,f.path)));
 panel.innerHTML='<div class="pickBar"><strong></strong><button id="pickAll">Select all</button><button id="pickNone">Clear</button></div><div class="fileList"></div><div class="pickBottom"><small>Open a file to preview it. Linked versions follow automatically.</small><button id="pickDone" class="action">Done</button></div>';
 const list=$('.fileList'), groups=[];
 function update(){
    for(const g of groups){
      const count=g.rows.filter(row=>draft.has(row.key)).length;
      g.box.checked=count===g.rows.length;g.box.indeterminate=count>0&&count<g.rows.length;
      g.total.textContent=count+' / '+g.rows.length;
      for(const row of g.rows){
        row.box.checked=draft.has(row.key);
        row.el.classList.toggle('picked',row.box.checked);
      }
    }
    $('.pickBar strong').textContent=draft.size+' of '+sum(state.parts)+' selected';
 }
 for(const p of parts){
   const head=document.createElement('div');head.className='groupHead';
   head.innerHTML='<input type="checkbox">'+cart(state.parts.indexOf(p))+'<strong>'+esc(p.id||p.name)+'</strong><small></small>';
   list.append(head);
   const group={box:head.querySelector('input'),total:head.querySelector('small'),rows:[],head,id:p.id};
   group.box.setAttribute('aria-label','All files in '+p.name);
   groups.push(group);
   group.box.onchange=()=>{
     for(const row of group.rows)group.box.checked?draft.add(row.key):draft.delete(row.key);
     update();
   };
   for(const f of p.files){
     const key=keyOf(p.id,f.path);
     const el=document.createElement('div');el.className='fileItem';
     el.innerHTML='<input type="checkbox"><button><span>'+esc(f.path)+'</span><em>'+esc(f.kind)+'</em>'+icon('right')+'</button>';
     const box=el.querySelector('input');
     box.setAttribute('aria-label','Include '+f.path);
     box.onchange=()=>{box.checked?draft.add(key):draft.delete(key);update()};
     group.rows.push({key,el,box});
     const tools=back=>{
       if(f.kind!=='New'&&f.kind!=='Link')add('File time machine',()=>timeMachine(p.id,f.path,back)).id='fileTime';
       if(['New','Edited'].includes(f.kind)&&!f.path.endsWith('.gitignore')&&f.path!=='.gitmodules'&&!f.path.endsWith('/'))
         add('Ignore file…',()=>ignoreFile(p,f.path,back,draft),'.gitignore').id='ignoreFile';
     };
     el.oncontextmenu=e=>{
       e.preventDefault();
       const pos=list.scrollTop;
       const nodes=[...panel.childNodes];
       const back=()=>{show('Choose files');dialog.className='pickerDialog';panel.replaceChildren(...nodes);list.scrollTop=pos};
       show('File options');text('p',f.path,'restoreTitle');
       add('Preview file',()=>{back();el.querySelector('button').click()});
       tools(back);add('Back to files',back);
     };
     el.querySelector('button').onclick=async()=>{
       const r=await request('diff',f.path,p.id);if(!r||!dialog.open)return;
       const position=list.scrollTop;
       const content=[...panel.childNodes];
       show('File preview');dialog.className='comparison';
       text('p',f.path);
       const back=()=>{
          show('Choose files');dialog.className='pickerDialog';
          panel.replaceChildren(...content);list.scrollTop=position;
       };
       const bar=text('div','','fileTools');
       add('Back to files',back);
       const toggle=add('',()=>{box.click();label()});
       function label(){toggle.textContent=box.checked?'✓ Included · Remove from save':'Include in save'}
       label();
       tools(back);
       bar.append(...panel.querySelectorAll(':scope > button'));
       const pre=text('pre','');
       for(const line of (r.text||'No text changes to preview.').split('\n')){
         const span=document.createElement('span');span.textContent=line+'\n';
         span.className=line.startsWith('+')?'add':line.startsWith('-')?'del':'';pre.append(span);
       }
     };
     list.append(el);
   }
 }
 $('#pickAll').onclick=()=>{for(const g of groups)for(const r of g.rows)draft.add(r.key);update()};
 $('#pickNone').onclick=()=>{draft.clear();update()};
 $('#pickDone').onclick=()=>{
   selection=draft.size===sum(state.parts)?null:draft;
   dialog.close();render();
   if(draft.size)$('#message').focus();
 };
 update();
 if(focus)groups.find(g=>g.id===focus)?.head.scrollIntoView({block:'start'});
 else list.scrollTop=scroll;
}
function pending(){return state.parts.find(p=>p.conflict||p.merging||p.rebasing||p.reverting)}
function combinePrompt(){
 show('Both sides have new saves');
 text('p','Replay your local saves on top of the updates to keep one timeline. You can choose what to keep if files disagree.');
 text('p','Rebasing gives replayed saves new IDs. If others already use your saves, choose Merge to keep the original history.','muted');
 add('Replay my saves',()=>request('combine','rebase'),'Rebase · Recommended',true);
 add('Keep both histories',()=>request('combine','merge'),'Merge');
 add('Later',()=>dialog.close());
}
function conflicts(){
 const p=pending();if(!p)return;
 const files=p.files.filter(f=>f.kind==='Conflict');
 show(files.length?'Choose what to keep':p.reverting?'Finish undo':p.rebasing?'Continue rebase':'Finish combining');
 text('h4',p.id||p.name);
 if(!p.merging&&!p.rebasing&&!p.reverting&&!p.unpacking){
    text('p','A different Git operation is in progress. Finish it in your editor before saving here.');
    add('Show project folder',()=>request('folder'));return;
 }
 if(files.length){
    if(p.unpacking)text('p','Incoming is the copy in your Backpack. After resolving, check Backpack for any remaining projects.');
    text('p',words(files.length,'file')+' left. Choose a version or edit the result by hand.');
    for(const f of files)add(f.path,()=>compare(p,f),'Compare ›');
 }else if(p.reverting){
    text('p','Finish undoing this save with your choices. The original stays in history.');
    add('Finish undo',()=>request('finish','',p.id),'',true);
 }else if(p.rebasing){
    text('p','Your choices are ready. SAVEPOINT will continue replaying your local saves and pause if another file needs a decision.');
    add('Continue rebase',()=>request('finish','',p.id),'',true);
 }else{
    text('p','All choices are in. Finish to make one local save with both histories.');
    text('p','This includes all changes already staged for the merge. Other edits stay in your folder.','muted');
    add('Finish combining',()=>request('finish','',p.id),'',true);
 }
 if(p.reverting)add('Cancel undo',()=>{
   show('Cancel undo?');
   text('p','Return to the state before undoing? Changes made while resolving this undo will be lost.');
   add('Keep working',conflicts,'',true);
   add('Cancel undo',()=>request('cancelUndo','',p.id));
 });
 if(p.rebasing)add('Cancel rebase',()=>{
   show('Cancel rebase?');
   text('p','Restore the original local saves in '+p.name+'? Choices and tracked edits made during this rebase will be lost.');
   add('Keep working',conflicts,'',true);
   add('Cancel rebase and restore saves',()=>request('abortRebase','',p.id));
 });
 add('Back to project',()=>dialog.close());
}
async function compare(p,f){
 const r=await request('compare',f.path,p.id);if(!r||!dialog.open)return;
 show('Choose what to keep');dialog.className='comparison';
 text('h4',p.name+'  /  '+f.path);
 text('p',r.link?'Choose which save this linked project should use.':p.reverting?'Compare your current file with the version before this save.':r.draft!=null?'Pick a whole version or combine the changes by hand.':'For large or binary files, pick a whole version or use your editor.','muted');
 const sides=text('div','','sideBySide');
 const choose=(key,label)=>{
   show('Confirm your choice');
   text('p',f.path);
   text('p',r.link?'Switch the linked project to this save? It will be downloaded if necessary.':key==='edited'?'Use the file currently saved on your computer?':r[key].deleted?'Delete this file from your working folder?':label+'? This replaces the entire working file, including any unsaved edits on disk.');
   text('p',p.unpacking?'Your Backpack copy will stay available.':p.rebasing?'Your choice becomes part of the replayed history. You can cancel before the rebase finishes.':'Both original versions will remain in the save history.','muted');
   add(label,()=>request('resolve',JSON.stringify({path:f.path,side:key,stamp:r.stamp}),p.id),'',true);
   add('Back to comparison',()=>compare(p,f));
 };
 const left=r.local.text.split('\n'),right=r.incoming.text.split('\n');
 let start=0,end=0;
 const length=Math.min(left.length,right.length);
 while(start<length && left[start]===right[start])start++;
 while(end<length-start && left[left.length-1-end]===right[right.length-1-end])end++;
 for(const [key,title] of [['local','My version'],['incoming',p.unpacking?'Backpack':p.reverting?'Before this save':'Incoming version']]){
   const card=document.createElement('section');sides.append(card);
   const heading=document.createElement('div');heading.innerHTML=cart(key==='local'?0:1)+title;card.append(heading);
   const pre=document.createElement('pre');card.append(pre);
   const lines=key==='local'?left:right;
   const mark=document.createElement('mark');mark.textContent=lines.slice(start,lines.length-end).join('\n');
   if(start)pre.append(lines.slice(0,start).join('\n')+'\n');
   pre.append(mark);
   if(end)pre.append('\n'+lines.slice(-end).join('\n'));
   pre.scrollTop=Math.max(0,mark.getBoundingClientRect().top-pre.getBoundingClientRect().top-42);
   const label=r[key].deleted?'Keep deletion':key==='local'?'Keep mine':p.reverting?'Use earlier version':'Keep incoming';
   const btn=document.createElement('button');btn.className='action';btn.textContent=label;
   btn.onclick=()=>choose(key,label);card.append(btn);
 }
 if(r.draft!=null)add('Edit by hand',()=>manualMerge(p,f,r),'In SAVEPOINT',true).id='editByHand';
 if(!r.link)add('Use my edited file',()=>choose('edited','Use edited file'),'From disk');
 add('Back to conflicts',conflicts);
}
const logRows=new Map();
function logCommand(entry){
 const log=$('#log');
 const atBottom=log.scrollHeight-log.scrollTop-log.clientHeight<34;
 if(entry.command){
   const row=document.createElement('div');row.className='command'+(entry.scan?' scan':'');
   const clock=new Date().toLocaleTimeString('en-GB',{hour12:false});
   row.innerHTML='<time>'+clock+'</time><b>'+esc(entry.folder)+'</b><code>'+esc(entry.command)+'</code><span>Running…</span>';
   logRows.set(entry.number,row);log.append(row);
   if(logRows.size>450){const oldest=logRows.keys().next().value;logRows.get(oldest).remove();logRows.delete(oldest)}
 }else{
   const row=logRows.get(entry.number);if(!row)return;
   const result=row.querySelector('span');
   result.className=!entry.exit?'success':entry.optional?'optional':'failed';
   result.textContent=(!entry.exit?'✓':entry.optional?'–':'Exit '+entry.exit)+' '+entry.elapsed+' ms';
 }
 if(atBottom)log.scrollTop=log.scrollHeight;
}
function toggleConsole(){
 const pane=$('#consolePane');
 pane.hidden=!pane.hidden;document.body.classList.toggle('showConsole',!pane.hidden);
 $('#consoleToggle').setAttribute('aria-expanded',String(!pane.hidden));
 $('#log').scrollTop=$('#log').scrollHeight;
}
function setupConsole(){
 $('#consoleToggle').onclick=$('#hideLog').onclick=toggleConsole;
 $('#emptyLog').onclick=()=>{logRows.clear();$('#log').replaceChildren()};
 $('#checks').onchange=e=>{$('#log').classList.toggle('verbose',e.target.checked);$('#log').scrollTop=$('#log').scrollHeight};
}
