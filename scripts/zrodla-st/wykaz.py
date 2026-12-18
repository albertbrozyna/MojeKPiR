import re,sys,json
L=open(sys.argv[1],encoding='utf-8').read().split('\n')
s=next(i for i,l in enumerate(L) if 'WYKAZ ROCZNYCH STAWEK AMORTYZACYJNYCH' in l)
e=next(i for i,l in enumerate(L) if i>s and re.match(r'\s*Ob\s*ja',l))
poz=None;st=None;out=[];cur=None
for l in L[s+1:e]:
    if 'Dziennik Ustaw' in l or not l.strip(): continue
    t=l.split()
    if t[:2]==['Symbol','KŚT'] or l.strip().startswith(('Pozycja','lub rodzaj','1 2 3 4')) or re.match(r'^\s*1\s+2\s+3\s+4\s*$',l): continue
    nums=[]
    while t and re.fullmatch(r'\d{1,3}(,\d)?',t[0]) and len(nums)<3: nums.append(t.pop(0))
    txt=' '.join(t)
    if len(nums)==3: poz,st,sym=nums
    elif len(nums)==2: st,sym=nums
    elif len(nums)==1: sym=nums[0]
    else:
        if cur is None: raise SystemExit('orphan: '+l)
        cur['opis']+=' '+txt; continue
    if re.fullmatch(r'0[1-8]',sym) and len(nums)<3: raise SystemExit('ambig: '+l)
    cur={'pozycja':poz,'stawka':st.replace(',','.'),'symbol':sym,'opis':txt};out.append(cur)
json.dump(out,open(sys.argv[2],'w',encoding='utf-8'),ensure_ascii=False,indent=0)
import collections;print(len(out),collections.Counter((x['pozycja'],x['stawka']) for x in out))
