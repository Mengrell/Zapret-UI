// npm install --prefix build/flag-tools --ignore-scripts flag-icons@7.3.2 @resvg/resvg-js@2.6.2 pngjs@7.0.0
const fs=require('node:fs');
const {Resvg}=require('../build/flag-tools/node_modules/@resvg/resvg-js');
const {PNG}=require('../build/flag-tools/node_modules/pngjs');
const root='build/flag-tools/node_modules/flag-icons',dir=root+'/flags/4x3/';
const codes=fs.readdirSync(dir).filter(x=>/^[a-z]{2}\.svg$/.test(x)).sort();
const cols=16,rows=Math.ceil(codes.length/cols);
const atlas=new PNG({width:cols*64,height:rows*48});
atlas.data.fill(0);
let css='';
for(const [i,name] of codes.entries()){
  const image=new Resvg(fs.readFileSync(dir+name),{fitTo:{mode:'width',value:64}}).render();
  if(image.height!==48)throw Error(name);
  const x=i%cols,y=Math.floor(i/cols);
  PNG.bitblt(PNG.sync.read(image.asPng()),atlas,0,0,64,48,x*64,y*48);
  css+='.v-flag[data-cc="'+name.slice(0,2).toUpperCase()+'"]{background-position:-'+x*32+'px -'+y*24+'px}\n';
}
fs.writeFileSync('src/Zapret.Desktop/Web/flags.css','.v-flag{display:inline-block;width:32px;height:24px;flex-shrink:0;border-radius:5px;box-shadow:0 0 0 1px #ffffff18;background:no-repeat url(data:image/png;base64,'+PNG.sync.write(atlas).toString('base64')+') 0 0/'+cols*32+'px '+rows*24+'px}\n'+css);
const license='ThirdPartyNotices.txt';
if(!fs.readFileSync(license,'utf8').includes('lipis/flag-icons'))
  fs.appendFileSync(license,'\n\nflag-icons 7.3.2 (https://github.com/lipis/flag-icons)\n'+fs.readFileSync(root+'/LICENSE','utf8').trimEnd()+'\n');
console.log(codes.length+' flags');
