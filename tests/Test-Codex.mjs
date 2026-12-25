import {createServer} from 'node:http';
import {spawn,execFileSync} from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
if(!process.cwd().startsWith('G:\\Project\\Pc\\AgentGuard'))throw Error("Run in AgentGuard");
const base=fs.mkdtempSync(path.resolve('.agentguard','codex-test-'));
const cwd=path.join(base,'fixture'), home=path.join(base,'home');
if (!base.startsWith('G:\\Project\\Pc\\AgentGuard\\')) throw Error('Wrong drive');
for(const folder of [cwd,home,path.join(cwd,'.git')]) fs.mkdirSync(folder,{recursive:true});
const env={...process.env,HOME:home,USERPROFILE:home,CODEX_HOME:home,LOCALAPPDATA:home,APPDATA:home,AGENTGUARD_DATA_ROOT:path.join(base,'ledger')};
// Launch a standalone CLI with its own sandbox, not the desktop process identity.
for (const name of Object.keys(env)) if (/^(CODEX_|OPENAI_)/.test(name) && name!=='CODEX_HOME') delete env[name];
const daemon=process.env.TEST_DAEMON||path.resolve('src/AgentGuard.Daemon/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/publish/AgentGuard.Daemon.exe');
const hooks=mode=>execFileSync(daemon,['hooks',mode,cwd],{env,encoding:'utf8'}).trim();
const log='info Restoring cached packages\n'.repeat(280)+'warning AG123 keep this\nBuild succeeded\n';
fs.writeFileSync(path.join(cwd,'build.log'),log);
let turn=0,output='';
const server=createServer(async(req,res)=>{
 if(req.method!=='POST'||!req.url.endsWith('/responses')){res.writeHead(404);res.end();return}
 let raw='';for await(const chunk of req)raw+=chunk;
 const body=JSON.parse(raw);
 const call=body.input.find(i=>i.type==='function_call_output');
 if(call) output=typeof call.output==="string"?call.output:JSON.stringify(call.output);
 const tool=body.tools.find(t=>['shell_command','exec_command'].includes(t.name));
 if(!tool)console.log(body.tools.map(t=>t.name));
 res.writeHead(200,{'Content-Type':'text/event-stream'});
 const send=(type,fields)=>res.write('event: '+type+'\ndata: '+JSON.stringify({type,...fields})+'\n\n');
 const id='resp_'+(++turn);
 send('response.created',{response:{id,status:'in_progress'}});
 const item=turn===1&&tool?{type:'function_call',name:tool.name,call_id:'call_1',id:'fc_1',arguments:JSON.stringify(tool.name==='exec_command'?{cmd:'Get-Content build.log'}:{command:'Get-Content build.log'})}:
 {type:'message',role:'assistant',id:'msg_1',content:[{type:'output_text',text:'Done'}]};
 send('response.output_item.added',{output_index:0,item});
 send('response.output_item.done',{output_index:0,item});
 send('response.completed',{response:{id,status:'completed',output:[item]}});
 res.end();
});
server.listen(0,'127.0.0.1',async()=>{
 try {
 fs.writeFileSync(path.join(home,'config.toml'),[
 'model = "gpt-5.4"','model_provider = "fixture"','[model_providers.fixture]','name = "fixture"',
 'base_url = "http://127.0.0.1:'+server.address().port+'/v1"','wire_api = "responses"',
 '[projects.'+JSON.stringify(cwd)+']','trust_level = "trusted"'].join('\n'));
 for(const mode of ['disable','enable']){
 console.log(hooks(mode));turn=0;output='';
 if(mode==="enable"){
 const file=JSON.parse(fs.readFileSync(path.join(cwd,'.codex/hooks.json')));
 const cmd='"G:\\Component\\dotnet\\dotnet.exe" "'+daemon.replace(/exe$/,'dll')+'" hook codex "'+env.AGENTGUARD_DATA_ROOT+'"';
 const handlers=[{matcher:'Bash',hooks:[{type:'command',command:cmd,timeout:4}]}];
 const expected={hooks:{PreToolUse:handlers,PostToolUse:handlers}};
 if(JSON.stringify(file)!==JSON.stringify(expected)) throw Error('Unexpected hook');
 }
 // Only for the disposable CLI home after validating the exact generated command above.
 const p=spawn(process.env.TEST_CODEX||'codex.exe',['exec',...(mode==='enable'?['--dangerously-bypass-hook-trust']:[]),'-c','windows.sandbox="unelevated"','--skip-git-repo-check','--ephemeral','--sandbox','read-only','Read build.log'],{cwd,env,timeout:24000});
 p.stdin.end();p.stderr.on('data',d=>{if(/hook|ERROR codex_core::tools/i.test(d))console.log(d.toString().slice(0,400))});
 await new Promise(resolve=>p.on('close',code=>{console.log('exit',code);resolve()}));
 const count=output.split('Restoring').length-1;
 console.log({mode,turn,count,bytes:Buffer.byteLength(output),warning:output.includes('AG123'),sample:output.slice(0,150)});
 if(!output.includes('AG123')||(mode==='enable'?count>=100||!count:count<270))process.exitCode=1;
 }
 }finally{server.close()}
});
