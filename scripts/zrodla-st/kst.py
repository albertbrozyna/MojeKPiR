import re,sys,json
lines=open(sys.argv[1],encoding='utf-8').read().split('\n')
start=next(i for i,l in enumerate(lines) if re.match(r'\s*GRUPA 0\s',l))
end=next(i for i,l in enumerate(lines) if i>start and 'Klucz powiązań' in l)
CODE=r'\s*\b\d{2}\.\d{2}(?:\.[\d.]*\d)?\*?(?:\s*,\s*\d{2}\.\d{2}(?:\.[\d.]*\d)?\*?)*'
def clean(s): s=re.sub(r'\s\d{2}\*(?=\s|$)',' ',s); return re.sub(r'\s+',' ',re.sub(CODE,' ',s)).strip()
def isup(s): t=s.replace(' Hz',' HZ'); return any(c.isalpha() for c in t) and t.upper()==t
out=[];cur=None
for l in lines[start:end]:
    if 'Dziennik Ustaw' in l or re.match(r'\s*–\s*\d+\s*–',l): continue
    m=re.match(r'\s*GRUPA (\d)\s+(.*)$',l)
    if m: cur={'symbol':m.group(1),'nazwa':clean(m.group(2))};out.append(cur);continue
    m=re.match(r'\s+(\d{2,3})\s{2,}(.+)$',l)
    if m and isup(clean(m.group(2))):
        cur={'symbol':m.group(1),'nazwa':clean(m.group(2))};out.append(cur);continue
    s=clean(l)
    if not s: continue
    if cur and isup(s) and not re.match(r'^\d',s): cur['nazwa']+=' '+s; continue
    cur=None
json.dump(out,open(sys.argv[2],'w',encoding='utf-8'),ensure_ascii=False,indent=0)
from collections import Counter; print(len(out),Counter(len(x['symbol']) for x in out))
