"""Rebuild private UI fonts from the local OFL-licensed Noto SC variable fonts."""
import os
from pathlib import Path
here=Path(__file__).resolve().parent
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
content=''.join(p.read_text('utf-8-sig') for p in here.parent.glob('*.cs'))
chars=set(range(32,127))|{ord(c) for c in content+'中文游戏目录配音播放器松壑月渡燕影～。…×·' if ord(c)>127}
for style,weight in [('Serif',600),('Sans',500)]:
    name='Noto'+style+'SC'
    f=TTFont(Path(os.environ['WINDIR'])/'Fonts'/(name+'-VF.ttf'))
    copyright=f['name'].getDebugName(0)
    assert 'Adobe' in copyright and 'Open Font License' in f['name'].getDebugName(13)
    missing=chars-set(f.getBestCmap())
    assert not [c for c in missing if 0x3400<=c<=0x9fff],missing
    options=subset.Options()
    options.name_IDs=['*']
    options.layout_features=[]
    options.drop_tables+=['DSIG','STAT']
    crop=subset.Subsetter(options=options)
    crop.populate(unicodes=chars)
    crop.subset(f)
    instantiateVariableFont(f,{'wght':weight},inplace=True)
    family='YJ Voice '+style
    # Use a distinct family name and expose a single regular style for GDI and GDI+.
    fontname=f['name'];fontname.names=[]
    license=(here/(name.lower()+'-OFL.txt')).read_text('utf8')
    license=copyright+'\n\n'+license[license.index('SIL OPEN FONT LICENSE Version 1.1'):]
    for n,txt in [(0,copyright),(1,family),(2,'Regular'),(3,family+' UI subset 1.0'),
                  (4,family),(5,'Version 1.000'),(6,family.replace(' ','')),(13,license),
                  (14,'https://openfontlicense.org/')]:
        fontname.setName(txt,n,3,1,0x409)
    f['OS/2'].usWeightClass=400
    f['OS/2'].fsSelection=(f['OS/2'].fsSelection&~33)|64
    f['head'].macStyle=0
    f.save(here/(style+'.ttf'))
    print(family,len(chars),'characters', (here/(style+'.ttf')).stat().st_size,'bytes')
