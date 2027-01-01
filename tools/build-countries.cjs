// Справочник DB-IP Lite 12/2026, CC BY 4.0. Проверяем исходный CSV и сохраняем начала непрерывных диапазонов.
const fs=require('fs'), zlib=require('zlib'), crypto=require('crypto')
const csv=zlib.gunzipSync(fs.readFileSync(process.argv[2]))
if(crypto.createHash('sha1').update(csv).digest('hex')!=='54e57bdfda449e0be2dc91c3331e1a6aa6f5d7ac') throw Error('Wrong source CSV')
function ip(s){
  if(!s.includes(':'))return Buffer.from(s.split('.').map(Number))
  if(s.includes('.'))s=s.replace(/[\d.]+$/,ip=>Buffer.from(ip.split('.').map(Number)).toString('hex').replace(/^(.{4})/,'$1:'))
  const [a,b]=s.split('::').map(side=>side?side.split(':'):[])
  const parts=b?[...a,...Array(8-a.length-b.length).fill('0'),...b]:a
  if(parts.length!==8)throw Error(s)
  return Buffer.from(parts.map(x=>x.padStart(4,'0')).join(''),'hex')
}
const output=Buffer.alloc(4+711243*18)
let offset=4,count4=0,last
for(const line of csv.toString().trim().split('\n')){
  const [first,end,code]=line.split(',')
  const key=ip(first),limit=ip(end)
  if(last&&key.length===last.length){
    const next=Buffer.from(last)
    for(let i=next.length-1;i>=0;i--){next[i]++;if(next[i])break}
    if(key.compare(next)!==0)throw Error('Gap at '+first)
  }
  if(key.length===4)count4++
  if(key.compare(limit)>0||!/^[A-Z]{2}$/.test(code)) throw Error(line)
  key.copy(output,offset); offset+=key.length
  output.write(code,offset,2);offset+=2
  last=limit
}
output.writeUInt32LE(count4)
fs.mkdirSync('data',{recursive:true})
const packed=zlib.brotliCompressSync(output.subarray(0,offset),{params:{[zlib.constants.BROTLI_PARAM_QUALITY]:6}})
fs.writeFileSync('data/countries.br',packed)
console.log(count4,offset,packed.length)
