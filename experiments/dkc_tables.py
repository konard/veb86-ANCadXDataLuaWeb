"""Extract primary and HDZ order codes from read_dkc.py layout files."""
import csv
import re
import sys
from pathlib import Path

out = csv.writer(sys.stdout, lineterminator='\n')
out.writerow('family page height width thickness second length article hdz'.split())
seen = set()
for family,pages in (('S5',[*range(8,14),33,34,35,36,37,38,40,41,42,43,44,45,46,48,49,50,51,52,56]),
                     ('L5',[7,8,9,*range(18,25)]), ('F5',[7,8,9])):
    for page in pages:
        height = None
        for line in Path(sys.argv[1],f'{family}-{page:02}.txt').read_text().splitlines():
            line = ' '.join(line.split())
            if re.fullmatch('H(50|80|100)', line):
                height = int(line[1:])
            if not height or not re.match('[0-9]',line):
                continue
            match = re.search(r' (\w+) \1HDZ\b',line)
            if not match:
                continue
            code = match[1]
            if code.startswith(('38','LK')):
                continue
            values = line[:match.start()].removeprefix('3000 ').split()
            width = values[0].rstrip('*')
            length,second,thickness = '', '', ''
            if page<14:
                thickness = values[1].replace(',','.')
                length=3000
            elif page==40:
                length=600
            elif page==56:
                second,length=values[1:3]
            elif page in (51,52):
                width,second=values[-3:-1]
            elif page==41:
                length=values[1]
            if code in seen:
                continue
            seen.add(code)
            out.writerow([family,page,height,width,thickness,second,length,code,code+'HDZ'])

# Pair fittings with the adjacent cover columns in the L5 selection tables.
with open('catalog/ladder.csv','w',newline='',encoding='utf8') as file:
    out=csv.writer(file,lineterminator='\n')
    out.writerow(['page','stock','fittings','covers'])
    for page in (26,28,30):
        def codes(n,prefix):
            text=Path(sys.argv[1],f'L5-{n}.txt').read_text(encoding='utf8')
            return re.findall(r'\b'+prefix+r'\d{4}(?:HDZ)?',text)
        stock=codes(page,'LL')
        fits=codes(page,'L[CTXE]')
        lids=codes(page+1,'LK')
        assert len(stock)==10 and len(fits)==70 and len(lids)==60
        for i,key in enumerate(stock):
            out.writerow([page,key,' '.join(fits[7*i:7*i+7]),' '.join(lids[6*i:6*i+6])])

# Collect only literal S5 order codes printed in each selection table.
with open('catalog/sheet.csv','w',newline='',encoding='utf8') as file:
    out=csv.writer(file,lineterminator='\n')
    out.writerow(['page','height','codes'])
    for page in range(76,88):
        text=Path(sys.argv[1],f'S5-{page}.txt').read_text(encoding='utf8')
        height=re.search(r'\bH(50|80|100)\b',text)[1]
        codes=re.findall(r'\b3\d{4}(?:HDZ)?\b',text)
        out.writerow([page,height,' '.join(dict.fromkeys(codes))])

with open('catalog/wire.csv','w',newline='',encoding='utf8') as file:
    out=csv.writer(file,lineterminator='\n')
    out.writerow(['height','width','adapter','branchKits'])
    folder=Path(sys.argv[1])
    table=(folder/'F5-26.txt').read_text(encoding='utf8')
    for line in (folder/'F5-14.txt').read_text(encoding='utf8').splitlines():
        if re.fullmatch('H(50|80|100)',line.strip()):
            height=line.strip()[1:]
        match=re.fullmatch(r'(\d+)\s+(FC1\d{4})',line.strip())
        if match:
            width,code=match.groups()
            kits=re.search(rf'\b{height}х{width}\s+(\d+)\b',table)[1]
            out.writerow([height,width,code,kits])
