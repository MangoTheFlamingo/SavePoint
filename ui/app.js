'use strict';
const $=s=>document.querySelector(s);
const bridge=window.chrome.webview;
const paths={
 pack:'M9 6V4a2 2 0 0 1 2-2h2a2 2 0 0 1 2 2v2M4 11q0-5 5-5h6q5 0 5 5v9q0 2-2 2H6q-2 0-2-2ZM4 13h16M8 22v-5h8v5M11 9.5h2',
 links:'M10 7l2-2a5 5 0 0 1 7 7l-3 3a5 5 0 0 1-7 0M14 17l-2 2a5 5 0 0 1-7-7l3-3a5 5 0 0 1 7 0',
 edit:'M4 16L16 4q2-2 4 0t0 4L8 20l-5 1zM14 6l4 4',
 dice:'M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2ZM8 8h.1M16 8h.1M12 12h.1M8 16h.1M16 16h.1',
 terminal:'M4 3h16q2 0 2 2v14q0 2-2 2H4q-2 0-2-2V5q0-2 2-2ZM6 8l4 4-4 4m7 0h5',
 up:'M12 21V3M4 11l8-8 8 8', down:'M12 3v18M4 13l8 8 8-8',
 right:'M9 5l7 7-7 7',chevron:'M5 9l7 7 7-7',minus:'M5 12h14',
 x:'M5 5l14 14M5 19L19 5',square:'M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2Z',
 check:'M4 12l5 5L20 6',branch:'M6 8v9M6 16c0-6 12-1 12-8M9 5a3 3 0 1 0-6 0 3 3 0 1 0 6 0M21 5a3 3 0 1 0-6 0 3 3 0 1 0 6 0M9 19a3 3 0 1 0-6 0 3 3 0 1 0 6 0',
 history:'M2 4v6h6M3 9a9 9 0 1 1 .8 8M12 7v5l3 2',
 gear:'M10 2h4l.6 2.6 2.1.9L19 4l2.8 3-1.6 2.3.9 2.1 2 .5v3l-2.6.6-1.1 2 1 2-3 2-2.1-1.6-2 .6L13 23H9l-.5-2.9-2-1-2.4 1.1-2.1-3 1.6-2.1-.7-2.1L1 12V9l2.6-.4 1.1-2L4 4.8l3-2 1.6 1.6Z M15.8 12a3.8 3.8 0 1 1-7.6 0 3.8 3.8 0 1 1 7.6 0',
 flag:'M4 22V3h2v1h5V3h4v1h5v10h-5v-1h-4v1H6v8Z',
 folder:'M2 6V5h8l2 3h10v12H2Z', plus:'M12 4v16M4 12h16'
};
const icon=name=>'<svg aria-hidden="true" viewBox="0 0 24 24" fill="'+(['gear','flag'].includes(name)?'currentColor':'none')+'" fill-rule="evenodd" stroke="currentColor" stroke-width="'+(name==='gear'?0: name==='flag'?1:2.6)+'" stroke-linecap="round" stroke-linejoin="round"><path d="'+paths[name]+'"/></svg>';
document.querySelectorAll('[data-icon]').forEach(el=>el.innerHTML=icon(el.dataset.icon));
const esc=v=>String(v).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c]);
const cart=i=>'<i class="cart" style="--color:'+['#ff542a','#8466f2','#04be92','#3089e3','#ffa807'][i%5]+'"></i>';
const dialog=$('dialog'),panel=$('#panel');
let state,recent=[],selected=0,busy=false,waiting,notice,account='',drafts=new Map();
const sum=parts=>parts.reduce((a,p)=>a+p.files.length,0);
const words=(n,label)=>n+' '+label+(n===1?'':'s');
const labels={start:'Opening your project…',open:'Choose a folder…',save:'Saving…',share:'Sharing…',update:'Checking for updates…',github:'Connecting to GitHub…',connect:'Checking the project…',clone:'Downloading project…',create:'Creating version…',switch:'Switching versions…'};
function status(msg=''){
 clearTimeout(notice);$('#status').textContent=msg || (state?.practice?'Practice project · Local only':'');
 if(msg&&!busy)notice=setTimeout(()=>status(),4800);
}
function show(title,html=''){
 dialog.className='';
 $('#caption').textContent=title;panel.innerHTML=html;
 if(!dialog.open)dialog.showModal();
 dialog.scrollTop=0;
}
function add(label,fn,extra='',action=false){
 const b=document.createElement('button');b.className=action?'action':'';
 b.innerHTML='<span>'+esc(label)+'</span>'+(extra?'<em>'+esc(extra)+'</em>':'');
 b.onclick=fn;panel.append(b);return b;
}
function text(tag,value,cls=''){
 const el=document.createElement(tag);el.textContent=value;el.className=cls;panel.append(el);return el;
}
let refreshing,amending=null;
const operations=['save','renameSave','share','update','combine','finish','abortRebase','clone','switch','create','undo','restore','cancelUndo','pack','unpack','discardPack','ignore','prepare','loadLinks'];
Object.assign(labels,{pack:'Packing changes…',unpack:'Restoring files…',loadLinks:'Loading linked projects…',prepare:'Preparing a local version…'});
async function request(op,value='',id=''){
 if(refreshing && op!=='refresh') await refreshing;
 if(busy)return Promise.resolve(null);
 busy=true;
 if(operations.includes(op))dialog.close();
 if(op!=='refresh'){document.body.classList.add('running');$('#busy').hidden=false}
 if(op!=='refresh'){status(labels[op]||'');if(labels[op])scenery.set('working')}
 return new Promise(resolve=>{waiting=resolve;bridge.postMessage({op,value,id})});
}
bridge.addEventListener('message',({data})=>{
 const {op,result,error}=data;
 if(op==='command'){logCommand(data.entry);return}
 if(op==='loginFinished'){
   if(!busy&&dialog.open&&$('#githubWaiting')){
     if(data.success)github();
     else githubPanel({user:'',items:[],canceled:true});
   }
   return;
 }
 busy=false;document.body.classList.remove('running');$('#busy').hidden=true;
 const done=waiting;
 if(error){
   if(op==='resolve' && $('#editError')){
     $('#editError').textContent=error;done(null);return;
   }
   show('Couldn’t finish');text('p',error);
   if(!state){add('Open a different project',()=>request('open'));add('Open practice project',()=>request('practice'))}
   else {add('Back to project',()=>dialog.close(),'',true);if(['share','clone','github','update'].includes(op))add('GitHub settings',github)}
   status();done(null);
   if(state && (operations.includes(op)||['resolve','compare'].includes(op))) request('refresh');
   return;
 }
 if(result.state){
   if(state?.root!==result.state.root) {
     if(state)drafts.set(state.root,$('#message').value);
     selected=0;amending=null;$('#message').value=drafts.get(result.state.root)||'';
     selection=null;
   }
   state=result.state;recent=result.recent;
   state.version=result.version;state.hasNotices=result.hasNotices;
   if(['undo','restore','pack','unpack','switch'].includes(op))selection=null;
   if(['pack','unpack','save','switch','create','undo'].includes(op))amending=null;
   if(op==='pack')$('#message').value='';
   if(op==='save'){$('#message').value='';selection=sum(state.parts)?new Set():null}
   if(!sum(state.parts))selection=null;
   if(op!=='refresh')dialog.close();
   render();
   if(op==='save')scenery.set('saved');
   if(['resolve','combine','finish','update','undo','unpack'].includes(op)&&pending())conflicts();
   document.body.dataset.ready='yes';
 }
 if(!result.state && state)scenery.set(sum(state.parts)?'idle':'clean');
 if(result.diverged)combinePrompt();
 if(op!=='refresh'||!notice)status(result.note);
 done(result);
});
function render(){
 const parts=state.parts,main=parts[0];
 selected=parts[selected]?selected:0;
 const active=parts[selected], visible=selected?[active,...parts.filter(p=>p.id.startsWith(active.id+'/'))]:parts;
 const changed=visible.filter(p=>p.files.length), count=sum(visible), total=sum(parts);
 const chosen=selectedFiles(),merging=pending();
 $('#links').hidden=parts.length===1;
 $('#amendOption').hidden=!state.canAmend||!!merging;
 if(!state.canAmend||merging||amending?.commit!==main.head)amending=null;
 $('#amend').checked=!!amending;
 $('#message').placeholder=amending?'Keep “'+amending.subject+'”':'What did you work on?';
 $('#picker').innerHTML=cart(0)+'<span>'+esc(state.name)+'</span>'+icon('chevron');
 $('#connection').innerHTML='<i class="led '+(main.linked?'':'local')+'"></i>'+(state.practice?'Practice':main.github?'GitHub':main.linked?'Connected':'Local');
 displayProfile();
 $('#projects').replaceChildren();
 parts.forEach((part,i)=>{
   let b=document.createElement('button');
   b.className='entry '+(i?'child ':'')+(i===selected?'selected':'');
   b.style.setProperty('--depth',Math.max(0,part.id.split('/').length-1));
   b.innerHTML=cart(i)+'<span>'+esc(part.name)+'</span>'+(part.missing?'<b>↓</b>':part.files.length?'<b>'+part.files.length+'</b>':'<i class="ok">'+icon('check')+'</i>');
   b.title=(part.id||state.root)+' · '+(part.missing?'Download in Linked projects':part.branch||'Pinned · Open Linked projects to edit');
   b.onclick=()=>{selected=i;render()};$('#projects').append(b);
 });
 $('h1').textContent=count?words(count,'change'):active.missing?'Not loaded':'All saved';
 $('#summary').textContent=changed.length>1?'Across '+changed.length+' parts of '+active.name:count?'In '+active.name:active.missing?'Get updates to download':active.name+' · '+(active.branch||'Linked version');
 $('#changes').replaceChildren();
 changed.forEach(p=>{
   const b=document.createElement('button');b.className='line';
   b.innerHTML=cart(parts.indexOf(p))+'<span>'+esc(p.name)+'</span><small>'+words(p.files.length,'file')+'</small>'+icon('right');
   if(merging)b.querySelector('small').textContent=p.conflict?'Choose versions':p.rebasing?'Continue rebase':p.merging?'Finish combining':words(p.files.length,'file');
   else if(chosen.length!==total)b.querySelector('small').textContent=chosen.filter(f=>f.id===p.id).length+' of '+p.files.length+' selected';
   b.onclick=()=>merging?conflicts():review(p.id);$('#changes').append(b);
 });
 if(!count){
   const b=document.createElement('button');b.className='line';
   b.innerHTML=icon(active.missing?'down':'check')+'<span>'+esc(active.missing?'Download linked projects':selected&&total?'See all changes':main.ahead?'Ready to share':'View save history')+'</span>'+icon('right');
   b.onclick=active.missing?linkedProjects:selected&&total?()=>{selected=0;render()}:selected?()=>historyPanel(active.id):main.ahead?share:()=>historyPanel();
   if(selected&&!total&&!active.missing)b.querySelector('span').textContent='View save history';
   $('#changes').append(b);
 }
 $('#review').disabled=$('#save').disabled=!total&&!merging;
 $('#message').disabled=!total||!!merging;
 $('#review span').textContent=merging?'Review choices':chosen.length===total?'Choose files':chosen.length+' of '+total+' selected';
 $('#save span').textContent=merging?'Resolve':chosen.length===total?'Save all':chosen.length?'Save '+words(chosen.length,'file'):'Choose files';
 if(amending&&chosen.length)$('#save span').textContent='Update save';
 $('#save').title=merging?'Choose which changes to keep':'Save the selected files';
 $('#save').classList.toggle('long', $('#save span').textContent.length>10);
 if(merging){
   $('h1').textContent=merging.conflict?'Choose a version':'Ready to finish';
   $('#summary').textContent=merging.name+(merging.unpacking?' · From Backpack':merging.reverting?' · Undoing a save':merging.rebasing?' · Replaying saves':' · Combining saves');
   $('#headline').classList.add('resolving');
   if(!count){$('#changes').replaceChildren();const b=document.createElement('button');b.className='line';b.textContent='Finish combining changes';b.onclick=conflicts;$('#changes').append(b)}
 }else $('#headline').classList.remove('resolving');
 $('#versions').title=main.branch||'Choose a version';
 scenery.set(total?'idle':'clean');
}
function projects(){
 show('Projects');add('Open local project',()=>request('open'),'Ctrl + O',true);
 add('Download from GitHub',github,'Owner / project');
 if(recent.length)text('h4','Recent projects');
 recent.forEach(path=>{let b=add(path.split(/[\\/]/).pop(),()=>request('recent',path),path===state.root?'Open':'');b.title=path});
 add('Practice with Yagi',()=>request('practice'),'Local only');
}
function settings(){
 show('Settings');add('Edit profile',editProfile);
 themeButton();
 if(state.parts.length>1)add('Linked projects',linkedProjects);
 text('h4','Project folder');text('p',state.root,'muted');
 add('Show in File Explorer',()=>request('folder'));
 add('Refresh changes',()=>{dialog.close();request('refresh')},'F5');
 add('GitHub',github,account||'Account and projects');
 if(state.parts[0].github)add('View on GitHub',()=>request('link'));
 add('Artwork and credits',credits);
}
function credits(){
 show('Artwork and credits');
 text('p','SAVEPOINT '+state.version+' · Windows x64');
 text('p','Mountain Goat Sprites by Sevarihk. Cropped, recolored and animated for the landscape.','muted');
 add('Mountain Goat Sprites',()=>request('link','goat'),'Sevarihk');
 add('Creative Commons Attribution 4.0',()=>request('link','license'),'CC BY 4.0');
 add('Clouds and Mountains',()=>request('link','mountains'),'FabinhoSC · CC0');
 add('Pixel Platformer',()=>request('link','kenney'),'Kenney · CC0');
 add('Pixel Art portraits',()=>request('link','avatars'),'DiceBear · CC0');
 if(state.hasNotices)add('Third-party notices',async()=>{
   const r=await request('notices');if(!r||!dialog.open)return;
   show('Third-party notices');add('‹ Back to credits',credits);text('pre',r.text);
 }).id='notices';
}
async function github(){
 show('GitHub','<p>Checking your account…</p>');
 const r=await request('github');if(!r||!dialog.open)return;
 githubPanel(r);
}
function githubPanel(r){
 account=r.user||'';show('GitHub');
 if(r.missing){
   text('p','SAVEPOINT couldn’t open GitHub CLI. Install it from GitHub, then check again. Your local projects still work.');
   add('Get GitHub CLI',()=>request('link','githubCli'),'cli.github.com',true);
   add('Check again',github);return;
 }
 if(r.signingIn){
   text('p','Follow the prompts in the GitHub window. Enter the one-time code on GitHub in your browser.').id='githubWaiting';
   text('p','Your projects will appear here when sign-in finishes.','muted');
   add('Refresh account',github);return;
 }
 if(r.unreachable){
   text('p','Couldn’t load your GitHub projects. Check your connection and try again.');
   add('Try again',github,'',true);return;
 }
 text('p',r.user?'Signed in as @'+r.user:r.canceled?'Sign-in didn’t finish. You can try again.':'Sign in to see your projects and share saves.');
 if(!r.user)add('Sign in with GitHub',async()=>{
   const result=await request('login');if(result&&dialog.open)githubPanel(result);
 },'',true).id='signIn';
 add('Refresh account',github);
 if(state.parts[0].github)add('View '+state.name+' on GitHub',()=>request('link'));
 text('h4','Download a trusted project');
 const field=document.createElement('input');field.placeholder='owner/project or GitHub URL';panel.append(field);
 const download=()=>request('clone',field.value);
 add('Choose download folder…',download,'',true);
 field.onkeydown=e=>{if(e.key==='Enter')download()};
 if(r.items.length)text('h4','Your projects');
 r.items.forEach(item=>add(item.nameWithOwner,()=>request('clone',item.nameWithOwner),item.isPrivate?'Private':'Public'));
}
function partPicker(id,callback) {
 const sel=document.createElement('select');
 state.parts.filter(p=>!p.missing).forEach(p=>sel.add(new Option(p.id||state.name,p.id)));
 sel.value=id;sel.onchange=()=>callback(sel.value);panel.append(sel);
}
function versions(id=''){
 const p=state.parts.find(p=>p.id===id&&!p.missing)||state.parts[0];id=p.id;
 show('Versions');partPicker(id,versions);
 text('p',p.branch?'Current version · '+p.branch:'This project is pinned to a save. Create a version to edit it.');
 if(id&&!p.branch)add('Prepare for editing',()=>request('prepare',p.head,id),'Create a local version',true);
 const input=document.createElement('input');input.placeholder='New version name';panel.append(input);
 add('Create and switch',()=>request('create',input.value,id),'',true);
 for(const branch of p.branches)add(branch,()=>request('switch',branch,id),branch===p.branch?'Current':'Switch').disabled=branch===p.branch;
}
function save(){
 if(pending())return conflicts();
 const files=selectedFiles();
 if(!files.length)return review();
 const value=$('#message').value.trim();
 if(!value&&!amending){$('#message').focus();status('Describe what you worked on first.');return}
 const pinned=state.parts.filter(p=>p.id&&!p.branch&&!p.missing&&files.some(f=>f.id===p.id||f.id.startsWith(p.id+'/')));
 const send=()=>request('save',JSON.stringify({message:value,files,amend:amending?.commit||'',prepare:!!pinned.length}));
 if(!state.practice||amending||pinned.length){
    show(amending?'Update your last save?':pinned.length?'Prepare linked projects?':'Save selected changes?');
    if(amending)text('p','Add the selected files to “'+amending.subject+'” in '+state.name+'. Linked projects get separate new saves.');
    if(value)text('p',(amending?'New description · ':'')+value,'restoreTitle');
    if(pinned.length)text('p','Create a local version at the current save for '+pinned.map(p=>p.name).join(', ')+'. Your edits stay in place.');
    for(const part of state.parts){
       const n=files.filter(f=>f.id===part.id).length;
       if(n)text('p',(part.id||part.name)+' · '+words(n,'file'));
    }
    text('p','Saves whole files locally. Linked project versions are recorded automatically.','muted');
    add(amending?'Update last save':pinned.length?'Prepare and save':'Save '+words(files.length,'file'),send,'',true).id='confirmSave';add('Change selection',()=>review());
 }else send();
}
async function share(){
 if(pending())return conflicts();
 const p=state.parts[0];
 show('Share '+state.name);
 if(!p.linked){
   text('p','Link this folder to an existing GitHub project. Use an empty GitHub project for a new upload. This step only connects the folder.');
   const field=document.createElement('input');field.placeholder='owner/project';panel.append(field);
   add('Connect to GitHub',()=>request('connect',field.value.trim()),'',true);
   add('Browse GitHub projects',github);return
 }
 if(sum(state.parts))text('p','Only completed saves will be shared. Unsaved files stay here.');
 text('p',state.practice?'Send your saves to the local practice copies. Nothing goes online.':'Send saved work to the connected projects, linked projects first.');
 const linked=await request('links');if(!linked||!dialog.open)return;
 for(const part of state.parts)text('p',part.name+' · '+(part.missing?'Missing':part.branch||'Pinned')+(part.id?linked.items.find(l=>l.id===part.id)?.shared?' · Shared':' · Needs sharing':'')+'\n'+(part.github||'origin'),'muted');
 if(state.parts.length>1)add('Review linked projects',linkedProjects);
 add('Share saves',()=>request('share'),'',true);
}
function update(){
 if(pending())return conflicts();
 show('Get updates');
 text('p','Bring in new saves for '+state.name+' and load the linked versions it uses.');
 if(sum(state.parts)){
    text('p','Save your changes or put them away first.');
    add('Open Backpack',backpack,'Put changes away',true);
 }else add('Get updates',()=>request('update'),'',true);
}
$('#links').onclick=linkedProjects;$('#backpack').onclick=backpack;
$('#amend').onchange=async e=>{
 const checked=e.target.checked;e.target.checked=false;
 amending=checked?(await request('lastSave'))?.item:null;
 render();$('#message').focus();
};
$('#settings').onclick=settings;$('#profile').onclick=editProfile;$('#picker').onclick=projects;
$('#connection').onclick=github;$('#save').onclick=save;$('#review').onclick=()=>pending()?conflicts():review();
setupConsole();
$('#history').onclick=()=>historyPanel(state.parts[selected].missing?'':state.parts[selected].id);
$('#versions').onclick=()=>versions(state.parts[selected].id);
$('#share').onclick=share;$('#update').onclick=update;
$('#dismiss').onclick=()=>dialog.close();
dialog.oncancel=e=>{if(busy)e.preventDefault()};
document.querySelectorAll('[data-op]').forEach(b=>b.onclick=()=>bridge.postMessage({op:b.dataset.op}));
$('header').onmousedown=e=>{if(!e.target.closest('button')&&e.button===0) bridge.postMessage({op:e.detail===2?'zoom':'drag'})};
for(const [index,edge] of ['w','e','n','nw','ne','s','sw','se'].entries()){
 const el=document.createElement('div');el.className='resize';el.style.cursor=edge+'-resize';
 Object.assign(el.style,{top:edge.includes('s')?'auto':'0',bottom:edge.includes('n')?'auto':'0',left:edge.includes('e')?'auto':'0',right:edge.includes('w')?'auto':'0',height:/[ns]/.test(edge)?edge.length===2?'9px':'4px':'auto',width:/[we]/.test(edge)?edge.length===2?'9px':'4px':'auto'});
 el.onmousedown=()=>bridge.postMessage({op:'size',value:String(10+index)});document.body.append(el);
}
document.addEventListener('keydown',e=>{
 if(!dialog.open&&e.ctrlKey&&e.code==='Backquote'){e.preventDefault();toggleConsole();return}
 if(busy||dialog.open||!state)return;
 if(e.ctrlKey&&e.key==='o'){e.preventDefault();request('open')}
 if(e.key==='F5'){e.preventDefault();request('refresh')}
 if((e.target===$('#message')&&e.key==='Enter')||(e.ctrlKey&&e.key==='s')){e.preventDefault();if(!$('#save').disabled)save()}
});
function refresh(){
 if(state&&!busy&&!dialog.open&&document.hasFocus()){
    refreshing=request('refresh').finally(()=>refreshing=null);
 }
}
window.addEventListener('focus',refresh);setInterval(refresh,15000);
request('start');
