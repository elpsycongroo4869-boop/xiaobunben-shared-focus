"""Build the embedded card and transport from the pinned local MCP bundle."""
from pathlib import Path
import re,hashlib,json
here=Path(__file__).resolve().parent
vendor=here/'vendor'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
for n,h in json.loads((vendor/'hashes.json').read_text('utf8')).items():
    if sha(here/n)!=h:raise SystemExit('MCP source or runtime changed: '+n)
target=here/'runtime'
if list((target/'P03-Tunnel').glob('health-*.url')):raise SystemExit('Close the app before rebuilding')
dist=target/'package/dist'
launcher=target/'P03-Tunnel/p03.py'
code=(here/'connection.py.in').read_text('utf8')
old='ui://debug-tool/p03-b-geometry.html'
new='ui://debug-tool/focus-v3.html'
server=dist/'server.js'
src=(vendor/'base-server.js').read_text('utf8')
assert old in src and new in code
first=src.index('  j(server, "debug-tool"')
last=src.index('  j(server, "debug-refresh"',first)
src=src[:first]+'''  j(server, "debug-tool", {
    title: "开始同步 · 小笨笨同频",
    description: "用户明确发送「打开「小笨笨同频」，同步当前对话。」或要求开始同步、开启同频、打开同频面板时，在当前对话打开小笨笨同频。不要为了回答阅读位置问题重复调用。无需提供密钥、配对码、正文或位置。",
    inputSchema:exports_external.object({}),
    _meta:{ui:{resourceUri}}
  }, async (_args,extra) => {
    // Correlate calls where supplied. Neither identifier grants permission.
    const meta=extra?.mcpReq?._meta??extra?._meta??{}, session=meta['openai/session'], subject=meta['openai/subject'];
    const tag=value=>createHash('sha256').update(JSON.stringify(value)).digest('hex');
    const focusAccount=tag(['device',process.env.FOCUS_PROFILE??'',typeof subject==='string'?subject:'']);
    const focusCard=typeof session==='string'&&session?tag([focusAccount,session]):focusUUID();
    return {content:[{type:'text',text:'已打开同频卡片。是否已同步以电脑端的宿主回执为准。'}],
      _meta:{focusCard,focusAccount}};
  });
'''+src[last:]
src=src.replace('session:exports_external.string(),pair:', 'session:exports_external.string(),brief:exports_external.boolean().optional(),pair:').replace('async args=>({content:[],_meta:{p03:await pull(args)}})', '''async args=>{
    const p03=await pull(args);
    if(p03.current&&args.brief)p03.current={text:p03.current.text};
    return {content:[],_meta:{p03}};
  }''')
src=src.replace('  G(server, resourceUri, resourceUri,', '  for(const uri of [resourceUri,"ui://debug-tool/focus-multi-v2.html","ui://debug-tool/focus-continuous-v1.html"]) G(server, uri, uri,').replace('{ uri: resourceUri, mimeType: L, text: html }','{ uri, mimeType: L, text: html }')
server.write_bytes(('// Adapted for Shared Focus V0.3: card metadata, refresh and UI routing.\nimport {randomUUID as focusUUID, createHash as focusHash} from "node:crypto";\n'+src.replace(old,new).replace("const tag=value=>createHash(","const tag=value=>focusHash(")).encode())
sdk=(vendor/'app-with-deps.js').read_text('utf8')
sym,=re.findall(r"([\w$]+) as App[,}]",sdk)
html=(here/'widget.html').read_text('utf8')
html=html.replace('import { App } from "@modelcontextprotocol/ext-apps/app-with-deps";',sdk+'\n;((App)=>{').replace('</script>','})('+sym+');\n</script>')
(dist/'mcp-app.html').write_bytes(html.encode())
for key,file in [('READING',here/'reading.mjs'),('FIXTURE',here/'fixture.mjs'),('SERVER',server),('HTML',dist/'mcp-app.html'),('INDEX',dist/'index.js')]:
    code=code.replace('@'+key+'@',sha(file).upper())
launcher.write_bytes(code.encode())
