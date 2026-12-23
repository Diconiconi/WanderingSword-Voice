"""Build a voice-only update for software 0.1.9 from two full voice libraries."""
import argparse
import hashlib
import os
import re
import shutil
import stat
import tempfile
import zipfile
import zlib
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

INDEX = "voice.tsv"
ROUTES = "YijianVoice/build/routes.tsv"
QING = "YijianVoice/build/Qingxu110.tsv"
GUARD = "YijianVoice/tools/AutoDialogue/guard.tsv"
META = {ROUTES, QING, GUARD}
PIN = {"standard":"8d40d6f2346af43336c6345783af99fe3be552b6e47c92100dd64595e34fdfd7",
       "lossless":"62d2625bb71cdfb6d2f11730c52bd74b4e8915e93483a1ee560c57fc9c38f56d"}
GRAPH = "2b421ad162d7cfc9543fa26bc62f9634f2818b0b2b46b2e5422404c17ed896c4"
LAYOUT = "2b4a1c5d2fe79870940c4e493827765bc8e4df51eff3d10a143f3d4de8d9426b"
HEX = re.compile(r"[0-9a-f]{64}").fullmatch
TAG = re.compile(r"[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}(?:-[a-z0-9]{1,16})?").fullmatch
MB = 1024**2


def check(ok, what):
    if not ok:
        raise ValueError(what)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def table(blob, pin=None):
    lines = blob.decode("utf-8").split("\n")
    magic, tag, tier = lines[0].split("\t")
    check(magic == "YijianVoiceData" and TAG(tag) and tier in PIN, "语音库版本无效")
    if tag == "0.1.7":
        check(digest(blob) == PIN[tier], "未核准的 0.1.7 清单")
    if pin:
        check(digest(blob) == pin.lower(), "清单 SHA256 与预期不符")
    rows = {}
    for line in lines[1:]:
        if not line:
            continue
        sha, size, name = line.split("\t")
        check(HEX(sha) and re.fullmatch("[0-9]+", size) and 0 <= int(size) < 512*MB, "文件记录无效")
        stem = f"YijianVoice/audio/{sha[:2]}/{sha}"
        audio = name == stem+".wav" or (tier=="standard" and name == stem+".opus")
        check(name not in rows and (name in META or (audio and int(size)>0)), "文件名越界或重复")
        rows[name] = (sha, int(size))
    check(META <= rows.keys() and 4 <= len(rows) <= 44189 and rows[GUARD][0] == GRAPH and
          rows[GUARD][1] == 3594509 and rows[ROUTES][1] < 32*MB and rows[QING][1] < MB, "缺少元数据或分支保护不符")
    return tier, tag, rows


def layout(raw, rows):
    owners, used, keys = {}, set(), []
    text = raw.decode("ascii")
    check(not re.search(r"[^\t\r\n\x20-\x7e]", text), "字幕映射包含控制字符")
    for line in text.splitlines():
        f = line.split("\t")
        check(len(keys)<87087 and len(f) in (1,7) and HEX(f[0]), "无效字幕键")
        keys.append(("\t".join(f[:3])+"\n").encode("ascii"))
        if len(f)==1:
            continue
        name = "YijianVoice/"+f[3]
        check(name not in META and name in rows and rows[name][0]==f[6], "路由引用错误")
        check(all(re.fullmatch("[0-9]+", x) for x in f[4:6]), "切片格式错误")
        start, end = map(int, f[4:6])
        check(0 <= start < end <= 2147483647 and
              (not name.endswith(".opus") or (start==0 and end<=120*44100)), "切片范围错误")
        check(owners.setdefault(f[2], f[4:]) == f[4:], "同一主位存在互相冲突的切片")
        used.add(name)
    check(len(keys)==87087 and len(owners)==44186 and used==rows.keys()-META and
          digest(b"".join(sorted(keys)))==LAYOUT, "字幕键、层级或主位变化，或存在孤立音频")


def inspect_members(z):
    members = {}
    for m in z.infolist():
        check(m.orig_filename==m.filename and m.filename not in members and m.flag_bits & ~0x80e == 0
              and m.compress_type in (0,8) and not m.is_dir() and not m.external_attr & 0x10
              and stat.S_IFMT(m.external_attr >> 16) in (0, stat.S_IFREG), "ZIP 文件名、类型或压缩方式异常")
        members[m.filename] = m
    check(len(members)<=44190 and INDEX in members and members[INDEX].file_size<=12*MB, "缺少有效 voice.tsv")
    return members


def verify_files(z, rows):
    def verify(name):
        with z.open(name) as f:
            check(hashlib.file_digest(f, "sha256").hexdigest()==rows[name][0], f"文件哈希不符 {name}")
    with ThreadPoolExecutor(max_workers=4) as pool:
        names = list(rows)
        for offset in range(0,len(names),512):
            list(pool.map(verify,names[offset:offset+512]))


def inspect(z, pin=None):
    members = inspect_members(z)
    blob = z.read(INDEX)
    tier, tag, rows = table(blob, pin)
    check(members.keys()-{INDEX} == rows.keys() and all(members[k].file_size==r[1] for k,r in rows.items()),
          "输入必须是清单与全部成员一一对应的完整语音库")
    raw = z.read(ROUTES)
    check(digest(raw)==rows[ROUTES][0], "路由摘要错误")
    layout(raw,rows)
    return tier, tag, blob, rows


def local(value, suffix=".zip"):
    p = Path(os.path.abspath(value))
    check(p.suffix.lower()==suffix and ":" not in str(p)[len(p.drive):] and not p.drive.startswith("\\\\"),
          "请使用本地 "+suffix+" 文件路径")
    for q in (p,*p.parents):
        check(not q.is_symlink() and not getattr(q,"is_junction",lambda:False)(), "路径含链接")
    return p


def emit(output, blob, changes, source):
    """Write only changed payloads. Recheck the complete output before publication."""
    check(not output.exists() and output.parent.is_dir(), "输出已存在或目录不存在，不覆盖旧包")
    with tempfile.NamedTemporaryFile(dir=output.parent, prefix=".voice-",delete=False) as temp:
        path = Path(temp.name)
    try:
        with zipfile.ZipFile(path,"w",compression=zipfile.ZIP_DEFLATED,compresslevel=3) as dest:
            dest.writestr(INDEX,blob)
            for name in changes:
                with source(name) as src, dest.open(name,"w") as out:
                    shutil.copyfileobj(src,out,MB)
        with zipfile.ZipFile(path) as delta:
            check(inspect_members(delta).keys()-{INDEX}==changes.keys() and delta.read(INDEX)==blob,
                  "输出文件集合校验失败")
            verify_files(delta,changes)
        if os.name=="nt":
            path.rename(output)
        else:
            os.link(path,output)
    finally:
        path.unlink(missing_ok=True)


def create(old, new, output, old_pin=None, new_pin=None):
    old, new, output = map(local,(old,new,output))
    check(not output.exists() and output.parent.is_dir(), "输出已存在或目录不存在，不覆盖旧包")
    with zipfile.ZipFile(old) as a, zipfile.ZipFile(new) as b:
        tier, before, prev, base = inspect(a,old_pin)
        other, after, blob, target = inspect(b,new_pin)
        check(tier==other, "不能跨标准版和无损版制作差量")
        check(before!=after or prev==blob, "清单变化后必须使用新版本号")
        changes = {name:row for name,row in target.items() if base.get(name)!=row}
        for z, label, rows in ((a,"旧库",base),(b,"新库",target)):
            print(f"正在校验{label} {len(rows)} 个文件", flush=True)
            verify_files(z,rows)
        emit(output,blob,changes,b.open)
    print(f"{tier} {before} → {after}   更新 {len(changes)-len(changes.keys()&META)} 个音频文件，"
          f"{len(changes.keys()&META)} 份元数据，另含完整 voice.tsv")
    print("目标清单 SHA256", digest(blob))
    with output.open("rb") as f:
        print("差量 ZIP SHA256",hashlib.file_digest(f,"sha256").hexdigest())
    return set(changes)


if __name__=="__main__":
    p=argparse.ArgumentParser(description="由同一音质的两个完整语音库生成差量 ZIP")
    p.add_argument("old",help="已核准的旧库 ZIP")
    p.add_argument("new",help="完整的新库 ZIP")
    p.add_argument("output",help="新建的差量 ZIP")
    p.add_argument("--old-pin",help="预期的旧库 voice.tsv SHA256")
    p.add_argument("--new-pin",help="预期的新库 voice.tsv SHA256")
    try:
        create(**vars(p.parse_args()))
    except (OSError,ValueError,RuntimeError,zipfile.BadZipFile,EOFError,zlib.error) as exc:
        p.exit(1, f"未生成差量包。{exc}\n")
