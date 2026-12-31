"""Serve the repository root locally and open experiments/product-card.html."""
import json
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'catalog'))
from combitech import catalog
items={d['article']:d for d in catalog()['devices']}
cards=[]
for code in ('35262','36002'):
    d=items[code]
    cards.append(dict(dict(bom=[],forming=[],joints=[],uid='DKC:'+code),**d))
Path(__file__).with_name('card.json').write_text(json.dumps(cards))
