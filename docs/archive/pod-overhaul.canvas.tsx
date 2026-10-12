import React, { useState } from 'react';

const states = [
  {name:'Ready', color:'#EDEDED', rest:36, expanded:36, shell:42, note:'Hover shell widens to 206. Preserve existing Ready content; measured height may exceed the reference.'},
  {name:'Working', color:'#98C7F3', rest:36, expanded:87, shell:206, note:'Retain current title and the existing recent-step feed.'},
  {name:'Error', color:'#F35A5D', rest:36, expanded:87, shell:206, note:'Hover geometry derived from Working. Retain command and error details.'},
  {name:'Success', color:'#2DC66B', rest:36, expanded:87, shell:206, note:'Hover geometry derived from Working. Retain summary, files, diff stats, and overflow count.'},
  {name:'Quota', color:'#F393C1', rest:36, expanded:64, shell:206, note:'Retain subtitle, refresh time, action text, and project/chat fields.'},
  {name:'Approval', color:'#F38040', rest:92, expanded:119, shell:206, note:'Always expanded. 92 is the short-command reference; 119 is multiline. Preserve all existing actions and badges.'},
];

export default function PodOverhaulReference() {
 const [expanded,setExpanded] = useState(true);
 return <main style={{fontFamily:'system-ui, sans-serif',background:'#f5f4f0',color:'#171717',minHeight:'100vh',padding:32}}>
  <div style={{maxWidth:1040,margin:'auto'}}>
   <p style={{fontSize:12,letterSpacing:2}}>POD / UI OVERHAUL PLAN</p>
   <h1 style={{fontSize:36,marginBottom:10}}>One shell. Room for the work.</h1>
   <p>Verified Figma dimensions and colors. These schematic previews show geometry, not replacement content or final font rendering.</p>
   <button onClick={()=>setExpanded(!expanded)} style={{padding:'10px 18px',borderRadius:8,border:'1px solid #bbb',background:'white',margin:'16px 0'}}>{expanded?'Show resting references':'Show expanded references'}</button>
   <div style={{display:'grid',gridTemplateColumns:'repeat(auto-fit,minmax(280px,1fr))',gap:16}}>
    {states.map(s=>{const width=s.name==='Ready'&&!expanded?42:206;const height=s.name==='Approval'?(expanded?119:92):(expanded?s.expanded:s.rest);return <section key={s.name} style={{background:'white',padding:22,borderRadius:16,border:'1px solid #e0ded8'}}>
     <h2 style={{fontSize:18,marginTop:0}}>{s.name}</h2>
     <div style={{height:135,position:'relative'}}>
      <div style={{position:'absolute',width,height:42,background:'black',borderRadius:10}}/>
      <div style={{position:'absolute',left:3,top:3,width:width-6,height,background:s.color,borderRadius:height>36?'8px 8px 16px 16px':8,transition:'height 300ms ease-out,width 300ms ease-out'}}/>
     </div>
     <strong>{s.color}</strong>
     <p style={{fontSize:13}}>Shell {width} × 42 · Card {width-6} × {height}</p>
     <p style={{fontSize:13,lineHeight:1.6,color:'#555'}}>{s.note}</p>
    </section>})}
   </div>
   <section style={{marginTop:24,padding:24,borderRadius:16,background:'#e7e6e0',lineHeight:1.7}}>
    <strong>Implementation rules</strong>
    <ul><li>3-unit inset; shell radius 10; card radius 8, expanding to 16 on bottom corners.</li><li>Keep all current content. Expanded heights grow when retained production fields need more room.</li><li>Geist for UI; Geist Mono for code. Bundle fonts with the app.</li><li>Hit testing covers shell and expanded card; transparent space passes through.</li><li>Keep existing hover delays and state/action behavior.</li></ul>
    <a href="https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=45-166">Figma source</a>
   </section>
  </div>
 </main>;
}
