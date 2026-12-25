import {execFileSync,spawnSync} from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';
if(process.cwd()!=='G:\\Project\\Pc\\AgentGuard')throw Error('Use AgentGuard workspace');
const base=fs.mkdtempSync(path.resolve('.agentguard','google-test-'));
const cwd=path.join(base,'fixture'),home=path.join(base,'home');
fs.mkdirSync(cwd);fs.mkdirSync(home);
const daemon=process.env.TEST_DAEMON||path.resolve('src/AgentGuard.Daemon/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/publish/AgentGuard.Daemon.exe');
const env={...process.env,HOME:home,USERPROFILE:home,LOCALAPPDATA:home,APPDATA:home,AGENTGUARD_DATA_ROOT:path.join(base,'ledger')};
const log='info Restoring cached packages\n'.repeat(280)+'warning AG123 keep this\nBuild succeeded\n';
fs.writeFileSync(path.join(cwd,'build.log'),log);
execFileSync(daemon,['hooks','enable',cwd],{env});
const group=JSON.parse(fs.readFileSync(path.join(cwd,'.agents/hooks.json'))).AgentGuard.PostToolUse[0];
assert.ok(new RegExp(group.matcher).test('read_file'));
const handler=group.hooks[0];
assert.equal(handler.command,'"G:\\Component\\dotnet\\dotnet.exe" "'+daemon.replace(/exe$/,'dll')+'" hook antigravity "'+env.AGENTGUARD_DATA_ROOT+'"');
const run=input=>JSON.parse(execFileSync(process.env.ComSpec,['/d','/c',handler.command],{input,encoding:'utf8',env,cwd}));
const result='Command exited with code 0.\n\n Command output:\n'+log;
const event={hookEventName:'PostToolUse',cwd,toolCall:{id:'fixture',name:'run_command',args:{CommandLine:'Get-Content build.log'}},error:'',result};
const {overwriteResult}=run(JSON.stringify(event));
assert.match(overwriteResult,/AG123/);
assert.match(overwriteResult,/Command exited with code 0/);
assert.ok(overwriteResult.length<result.length/5);
assert.deepEqual(run('bad event'),{});
assert.deepEqual(run(JSON.stringify({...event,error:'failed'})),{});
console.log('Windows handler contract passed',Buffer.byteLength(result),Buffer.byteLength(overwriteResult));
if(process.argv.includes('--live')){
 const before=JSON.parse(fs.readFileSync(path.join(env.AGENTGUARD_DATA_ROOT,'efficiency.json'))).Antigravity.Runs;
 const attempt=spawnSync('G:\\Component\\downloads\\agy-1.6.1.exe',['--no-server','--print-timeout','20s','--output-format','json','-p',
 'Use run_command to run Get-Content build.log exactly once. Report only the count of Restoring lines and the warning ID.'],{cwd,env,encoding:'utf8',timeout:30000});
 console.log(attempt.stdout?.slice(0,600));
 const after=JSON.parse(fs.readFileSync(path.join(env.AGENTGUARD_DATA_ROOT,'efficiency.json'))).Antigravity.Runs;
 if(attempt.status!==0||after<=before||!attempt.stdout.includes('AG123'))process.exitCode=1;
}
