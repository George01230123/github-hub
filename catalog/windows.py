"""Publish Windows-specific public metadata. Never fetch or run binaries."""
import concurrent.futures as cf
import json
from pathlib import Path
import re
import sys
import urllib.parse
from generate import read, today, recent, owner, root, now

def github(path):
    return read("https://api.github.com/"+path,True)

def discover(seeds):
    topics={
        "screenshot":("影音","屏幕截图和图像分享"),"screen-recorder":("影音","录制桌面和窗口"),
        "video-player":("影音","本地视频播放"),"music-player":("影音","播放音乐和管理曲库"),
        "launcher":("效率","快速启动应用和搜索"),"clipboard":("效率","剪贴板历史和快捷粘贴"),
        "note-taking":("效率","笔记记录与整理"),"productivity":("效率","桌面效率工具"),
        "markdown":("阅读","Markdown 文档工具"),"pdf":("阅读","PDF 文档工具"),
        "ebook":("阅读","电子书阅读与管理"),"file-manager":("系统工具","文件浏览与管理"),
        "windows-11":("系统工具","Windows 11 桌面工具"),"developer-tools":("开发","开发者工具"),
        "terminal":("开发","终端工具"),"editor":("开发","编辑器"),"game":("游戏","开源游戏")}
    ignored=re.compile(r"crack|activator|keygen|bypass|injector|exploit|cheat|malware|stealer|unlocker|patcher|kmsauto",re.I)
    query="topic:windows stars:>=500 archived:false is:public fork:false pushed:>="+(now.date()-__import__("datetime").timedelta(days=180)).isoformat()
    result={}
    for sort,page in [("stars",1+now.toordinal()%4),("updated",1)]:
        try:
            rows=github("search/repositories?"+urllib.parse.urlencode(dict(q=query,sort=sort,page=page,per_page=100)))["items"]
        except Exception as e:
            print("Discovery unavailable",type(e).__name__)
            continue
        for row in rows:
            repo=row["full_name"]
            if repo.lower() in seeds or repo.lower().startswith(owner) or ignored.search(repo+" "+(row["description"] or "")):continue
            if (row.get("license") or {}).get("spdx_id") in (None,"NOASSERTION","Other"):continue
            kind=next((v for k,v in topics.items() if k in row["topics"]),None)
            if kind:
                group,description=kind
                result[repo]=[row["name"],repo,group,description,"#7FE3C4"]
    return result

def refresh(pair):
    repo,app=pair
    try:
        r=github("repos/"+repo)
        if r["private"] or r["archived"] or r["disabled"] or r["fork"] or r["full_name"].lower()!=repo.lower():return None
        releases=[]
        for page in range(1,9):
            batch=github(f"repos/{repo}/releases?per_page=100&page={page}")
            releases.extend(v for v in batch if not v["draft"])
            if len(batch)<100:break
        else: return False
        latest=max((v for v in releases if not v["prerelease"]),key=lambda v:v["published_at"] or "",default={})
        if repo not in seed:
            if not recent(latest.get("published_at"),365) or r["stargazers_count"]<500:return None
            if not any(re.search(r".(exe|msi)$",a["name"],re.I) and not re.search("debug|unsigned|nightly|arm64|uninstall",a["name"],re.I) and a["browser_download_url"].lower().startswith("https://github.com/"+repo.lower()+"/releases/download/") for a in latest["assets"]):return None
        return dict(app=app,stars=r["stargazers_count"],downloads=sum(a["download_count"] for v in releases for a in v["assets"]),
            pushed=r["pushed_at"],published=latest.get("published_at") or "",tag=latest.get("tag_name",""),checked=today,
            added=old.get(repo,{}).get("added",today if repo not in seed else ""))
    except Exception as e:
        print("Unavailable",repo,type(e).__name__)
        return False

if __name__=="__main__":
    target=Path(sys.argv[1])
    seed=json.loads((root/"windows-seed.json").read_text("utf8"))
    old=json.loads(target.read_text("utf8"))["rows"] if target.exists() else {}
    known={**{k:v["app"] for k,v in old.items()},**seed}
    work={**known,**discover({k.lower() for k in known})}
    rows={}
    success=0
    with cf.ThreadPoolExecutor(4) as threads:
        for repo,updated in zip(work,threads.map(refresh,work.items())):
            if updated:
                if repo in seed:success+=1
                rows[repo]=updated
            elif updated is False and repo in old:rows[repo]=old[repo]
    if success<85:raise RuntimeError("Insufficient fresh data")
    additions=sorted((r for r in rows if r not in seed),key=lambda r:(rows[r]["added"],rows[r]["stars"]),reverse=True)
    for r in additions[60:]:del rows[r]
    print("Refreshed",success,"Total",len(rows),"New",len(set(rows)-set(known)))
    target.write_text(json.dumps(dict(schema=1,date=today,rows=rows),ensure_ascii=False,sort_keys=True,indent=2)+"\n","utf8")
