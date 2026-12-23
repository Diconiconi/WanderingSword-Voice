"""Build a voice-only update for software 0.1.9 from an approved WAV list."""
import argparse
import hashlib
import io
import re
import struct
import zipfile
import zlib
from pathlib import Path
from delta import (META, MB, GUARD, ROUTES, QING, HEX, TAG, check, digest, local, inspect,
                   verify_files, table, layout, emit)


def wav(path, sha):
    """Accept the same legacy RIFF PCM16 format as Output.cs, without changing the bytes."""
    with path.open("rb") as f:
        tag, size, kind = struct.unpack("<4sI4s", f.read(12))
        total = size+8
        check(tag==b"RIFF" and kind==b"WAVE" and total==path.stat().st_size<512*MB, "无效 WAV 容器")
        channels = data = None
        while f.tell()<total:
            key, n = struct.unpack("<4sI", f.read(8))
            end = f.tell()+n+(n&1)
            check(end<=total,"WAV 数据块越界")
            if key==b"fmt ":
                check(n>=16 and channels is None,"WAV 格式块无效")
                code,channels,hz,bps,align,bits=struct.unpack("<HHIIHH",f.read(16))
                check(code==1 and channels in (1,2) and hz==44100 and bits==16 and
                      align==2*channels and bps==44100*align, "需要 PCM16、44100 Hz、单声道或双声道 WAV")
            elif key==b"data":
                check(data is None,"重复 WAV 数据块")
                data=n
            f.seek(end)
        check(channels and data and data%(2*channels)==0,"PCM 数据不完整")
        f.seek(0)
        check(hashlib.file_digest(f,"sha256").hexdigest()==sha, "替换 WAV 的 SHA256 不符")
    return total, data//(2*channels)


def replacements(tsv,owners):
    lines=tsv.read_text(encoding="utf-8-sig").splitlines()
    check(lines and lines[0]=="owner_id\tfile\tsha256\tstart\tend", "替换清单表头错误")
    edits, clips, files = {}, {}, {}
    for n,line in enumerate(lines[1:],2):
        if not line:
            continue
        owner,raw,sha,a,b=line.split("\t")
        sha=sha.lower()
        check(owner in owners and owner not in edits and HEX(sha) and raw, f"第 {n} 行主位未知、重复或摘要无效")
        check(re.fullmatch("[0-9]+",a) and re.fullmatch("[0-9]+",b),f"第 {n} 行帧区间格式错误")
        x=Path(raw)
        check(x.is_absolute() or (not x.anchor and ".." not in x.parts), "相对路径不得越过清单目录")
        path=local(tsv.parent/x,".wav")
        if (path,sha) not in clips:
            clips[path,sha]=wav(path,sha)
        length, frames=clips[path,sha]
        check(0<=int(a)<int(b)<=frames,f"第 {n} 行帧区间越界")
        key=f"YijianVoice/audio/{sha[:2]}/{sha}.wav"
        files[key]=(path,sha,length)
        edits[owner]=[key[len("YijianVoice/"):],str(int(a)),str(int(b)),sha]
    check(edits,"没有替换记录")
    return edits,files


def patch(old, approved, output, version=None,old_pin=None,verify_base=False):
    old,tsv,output=local(old),local(approved,".tsv"),local(output)
    check(not output.exists() and output.parent.is_dir(),"输出目录缺失或文件已存在")
    with zipfile.ZipFile(old) as z:
        tier,prior,_,base=inspect(z,old_pin)
        route_rows=[l.split("\t") for l in z.read(ROUTES).decode("ascii").splitlines()]
        owners={r[2] for r in route_rows if len(r)==7}
        edits,files=replacements(tsv,owners)
        verify_files(z,base if verify_base else {k:base[k] for k in META | (files.keys() & base.keys())})
        qing=z.read(QING)
    used,allowed,changed=set(),set(),set()
    for r in route_rows:
        if len(r)==1:
            continue
        if r[2] in edits and r[3:]!=edits[r[2]]:
            changed.add(r[2])
            r[3:]=edits[r[2]]
        used.add("YijianVoice/"+r[3])
        allowed.add("\t".join([r[2],*r[4:]]))
    check(changed,"替换清单与原库相同，无需补丁")
    routes="".join("\t".join(r)+"\n" for r in route_rows).encode("ascii")
    filtered="".join(l for l in qing.decode("ascii").splitlines(True) if
                     l.rstrip("\r\n") in allowed).encode("ascii")
    metadata={QING:filtered, ROUTES:routes}
    target={k:base[k] for k in used if k in base}
    target[GUARD]=base[GUARD]
    for name,(_,sha,length) in files.items():
        target[name]=(sha,length)
    for name,data in metadata.items():
        target[name]=(digest(data),len(data))
    version=version or prior.split("-")[0]+"-r"+digest(routes)[:12]
    check(TAG(version) and version!=prior, "新版本号无效或沿用旧版本号")
    lines=sorted(f"{sha}\t{size}\t{k}\n" for k,(sha,size) in target.items())
    blob=(f"YijianVoiceData\t{version}\t{tier}\n"+"".join(lines)).encode("ascii")
    _,_,rows=table(blob)
    layout(routes,rows)
    changes={k:row for k,row in rows.items() if base.get(k)!=row}
    def source(k):
        return io.BytesIO(metadata[k]) if k in metadata else files[k][0].open("rb")
    emit(output,blob,changes,source)
    print(f"{tier} {prior} → {version}，变动 {len(changed)} 个主位，写入 {len(changes.keys()-META)} 个 WAV")
    print("目标清单 SHA256",digest(blob))
    with output.open("rb") as f:
        print("差量 ZIP SHA256",hashlib.file_digest(f,"sha256").hexdigest())
    return changes


if __name__=="__main__":
    p=argparse.ArgumentParser(description="按已有主位替换已审核 WAV，生成配音差量包")
    p.add_argument("old",help="核准的完整语音库 ZIP")
    p.add_argument("approved",help="已审核替换清单 TSV")
    p.add_argument("output",help="新建差量 ZIP")
    p.add_argument("--version",help="目标语音版本，默认按路由生成")
    p.add_argument("--old-pin",help="预期的原库 voice.tsv SHA256")
    p.add_argument("--verify-base",action="store_true",help="额外读取和校验全部旧音频")
    try:
        patch(**vars(p.parse_args()))
    except (OSError,ValueError,RuntimeError,zipfile.BadZipFile,EOFError,zlib.error,struct.error) as exc:
        p.exit(1,f"未生成补丁。{exc}\n")
