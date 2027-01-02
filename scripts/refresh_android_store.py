"""Refresh the Android discovery snapshot with authenticated GitHub CLI."""
import concurrent.futures, datetime, json, pathlib, re, subprocess

root = pathlib.Path(__file__).resolve().parents[1] / 'android/src/main'
catalog = next(root.glob('java/**/PhoneCatalog.java'))
output = root / 'assets/store.json'

def fetch(repo):
    def api(path='', *flags):
        return json.loads(subprocess.check_output(
            ['gh','api','repos/'+repo+path,*flags],timeout=150))
    r = api()
    if r['private']:
        raise ValueError(repo)
    releases = [v for page in api('/releases?per_page=100','--paginate','--slurp')
                for v in page if not v['draft']]
    latest = max((v for v in releases if not v['prerelease']),
                 key=lambda v:v['published_at'] or '',default={})
    downloads = sum(a['download_count'] for v in releases for a in v['assets'])
    print(repo, r['stargazers_count'], downloads, flush=True)
    return repo, dict(stars=r['stargazers_count'], downloads=downloads,
                      pushed=r['pushed_at'], language=r['language'] or '',
                      tag=latest.get('tag_name',''), published=latest.get('published_at',''))

if __name__ == '__main__':
    repos = re.findall(r'^\s*"[^|]+\|([^|]+)\|',catalog.read_text('utf8'),re.M)
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        rows = dict(pool.map(fetch,repos))
    output.parent.mkdir(exist_ok=True)
    output.write_text(json.dumps(dict(date=datetime.date.today().isoformat(),rows=rows),
                                 ensure_ascii=False,indent=2)+'\n','utf8')
