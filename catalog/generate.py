"""Build the public Android feed. Only public metadata, never APKs or user history."""
import concurrent.futures as cf
import datetime as dt
import json
import os
from pathlib import Path
import re
import sys
import time
import urllib.request as net

now = dt.datetime.now(dt.timezone.utc)
today = now.date().isoformat()
root = Path(__file__).parent
owner = "george01230123/"
token = os.getenv("GH_TOKEN")
def read(url, github=False):
    headers = {"User-Agent": "GitHubHub-catalog"}
    if github and token:
        headers["Authorization"] = "Bearer " + token
    for attempt in range(2):
        try:
            with net.urlopen(net.Request(url, headers=headers), timeout=45) as r:
                return json.load(r)
        except Exception as e:
            if attempt or getattr(e, "code", 0) in (403,404,429):
                raise
            time.sleep(2)

def recent(date, days):
    return date and date[:10] >= (now.date()-dt.timedelta(days=days)).isoformat()

def category(tags):
    for group, words in [
        ("游戏","game|puzzle|arcade"),("阅读","reading|book|news|rss"),
        ("音频","music|audio|podcast"),("地图","navigation|map|location"),
        ("开发","development|programming"),("日程","calendar|alarm"),
        ("文件","file|sync"),("社交","social|messaging|communication"),
        ("影音","multimedia|graphics|video|gallery"),("生活","health|food|sport"),
        ("效率","productivity|writing|office")]:
        if re.search(words, " ".join(tags), re.I):
            return group
    return "工具"

def candidates(index, known):
    seen = {k.lower() for k in known}
    ids = {x["app"][4] for x in known.values()}
    for package, record in index:
        m = record["metadata"]
        match = re.fullmatch(r"https://github.com/([a-zA-Z0-9-]+/[\w.-]+)/?",m.get("sourceCode",""),re.ASCII)
        if not match or package in ids or not re.fullmatch(r"[a-zA-Z0-9_.]+",package): continue
        repo = match[1].removesuffix(".git")
        if repo.lower().startswith(owner) or repo.lower() in seen: continue
        if m["lastUpdated"]/1000 < now.timestamp()-365*86400:continue
        summary=m.get("summary",{}).get("zh-CN","").strip()
        names=m.get("name",{})
        name=names.get("en-US") or names.get("zh-CN")
        if not name or not re.search("[一-龥]",summary) or "|" in name+summary:continue
        if not m.get("license") or m.get("antiFeatures"):continue
        assets={}
        for key,source in (("icon",m.get("icon",{})),("shot",m.get("screenshots",{}).get("phone",{}))):
            items=source.get("zh-CN") or source.get("en-US") or next(iter(source.values()),[])
            if not isinstance(items,list):items=[items]
            valid=[i for i in items if 0<i["size"]< (250000 if key=="icon" else 2500000) and i["name"].startswith("/"+package+"/") and re.fullmatch(r"/[a-zA-Z0-9/_=.+-]+",i["name"]) and ".." not in i["name"]]
            if valid:assets[key]=min(valid,key=lambda i:i["size"])
        if len(assets)!=2:continue
        seen.add(repo.lower())
        yield repo,dict(app=[name[:60],repo,category(m.get("categories",[])),summary[:140],package],added=today,**assets)

def refresh(pair):
    repo,previous=pair
    def api(path):
        return read("https://api.github.com/repos/"+repo+path,True)
    try:
        r=api("")
        if r["private"] or r["archived"] or r["disabled"] or r["full_name"].lower()!=repo.lower():return None
        if "added" in previous and (r["fork"] or r["stargazers_count"]<100 or not recent(r["pushed_at"],365)):return None
        releases=[]
        for page in range(1,11):
            batch=api("/releases?per_page=100&page="+str(page))
            releases.extend(v for v in batch if not v["draft"])
            if len(batch)<100:break
        else:raise ValueError("too many releases")
        latest=max((v for v in releases if not v["prerelease"]),key=lambda v:v["published_at"] or "",default={})
        if "added" in previous:
            if not recent(latest.get("published_at"),365):return None
            if not any(a["name"].lower().endswith(".apk") and not re.search("debug|nightly|unsigned",a["name"],re.I) and a["browser_download_url"].lower().startswith("https://github.com/"+repo.lower()+"/releases/download/") for a in latest["assets"]):return None
        count=sum(a["download_count"] for v in releases for a in v["assets"])
        return dict(previous,stars=r["stargazers_count"],downloads=count,language=r["language"] or "",pushed=r["pushed_at"],published=latest.get("published_at") or "",tag=latest.get("tag_name",""),checked=today)
    except Exception as e:
        print("Unavailable",repo,type(e).__name__,flush=True)
        return False

def main():
    target=Path(sys.argv[1])
    seed=json.loads((root/"seed.json").read_text("utf8"))
    old=json.loads(target.read_text("utf8"))["rows"] if target.exists() else {}
    known={**seed,**old}
    new={}
    try:
        index=json.loads(Path(sys.argv[2]).read_text("utf8")) if len(sys.argv)>2 else read("https://f-droid.org/repo/index-v2.json")
        ordered=sorted(index["packages"].items(),key=lambda x:-x[1]["metadata"]["lastUpdated"])
        import itertools
        pool=list(itertools.islice(candidates(ordered,known),160))
        offset=(now.toordinal()*13)%max(len(pool),1)
        new=dict(pool[:12]+(pool+pool)[offset:offset+25])
    except Exception as e:
        print("F-Droid unavailable",type(e).__name__)
    rows={}
    success=0
    with cf.ThreadPoolExecutor(4) as threads:
        work={**new,**known}
        for repo,updated in zip(work,threads.map(refresh,work.items())):
            if updated:
                if repo in known:success+=1
                rows[repo]=updated
            elif updated is False and repo in known:rows[repo]=known[repo]
    if success<len(known)*0.8:raise RuntimeError("Insufficient fresh data")
    additions=sorted((r for r in rows if r not in seed),key=lambda r:(rows[r]["added"],rows[r]["stars"]),reverse=True)
    for r in additions[70:]:del rows[r]
    if len(rows)<100:raise RuntimeError("Incomplete feed")
    print("Refreshed",success,"Total",len(rows),"Discovered",len(set(rows)-set(known)))
    target.write_text(json.dumps(dict(schema=1,date=today,rows=rows),ensure_ascii=False,sort_keys=True,indent=2)+"\n","utf8")

if __name__=="__main__":main()
