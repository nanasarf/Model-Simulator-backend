// Read/transpile the existing consumer for headless protocol testing; never writes frontend files.
const path=require('node:path'),fs=require('node:fs'),Module=require('node:module'),crypto=require('node:crypto');
module.exports=function(frontendRoot){
  const root=path.resolve(frontendRoot),ts=require(path.join(root,'node_modules/typescript'));
  function load(relative){
    const file=path.join(root,relative),source=fs.readFileSync(file,'utf8');
    const compiled=ts.transpileModule(source,{compilerOptions:{module:ts.ModuleKind.CommonJS,target:ts.ScriptTarget.ES2022,esModuleInterop:true}}).outputText;
    const instance=new Module(file,module);instance.filename=file;instance.paths=Module._nodeModulePaths(path.dirname(file));instance._compile(compiled,file);
    return {exports:instance.exports,sha256:crypto.createHash('sha256').update(source).digest('hex')};
  }
  const presence=load('src/features/world/presence.ts'),bridge=load('src/features/world/bridge.ts');
  return {...presence.exports,...bridge.exports,sourceSha256:presence.sha256};
};
