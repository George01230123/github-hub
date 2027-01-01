package io.github.george01230123.githubhub;

import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.*;
import android.provider.Settings;
import android.text.*;
import android.view.*;
import android.view.inputmethod.*;
import android.widget.*;
import java.util.*;
import java.util.concurrent.*;
import java.io.*;
import org.json.*;
import okhttp3.*;

public final class MainActivity extends Activity {
    static final int BG=0xff0c1421,CARD=0xff172536,FG=0xfff0f5fc,MUTED=0xffacbed2,MINT=0xff65e6c1,BLUE=0xff99c7ff;
    static final String WEB="https://github.com/";
    final Handler ui=new Handler(Looper.getMainLooper());
    final ExecutorService pool=Executors.newFixedThreadPool(3);
    SharedPreferences p;
    LinearLayout body,nav;
    ScrollView scroll;
    int tab,generation;
    String current="",query="",path="",section="";
    PublicTree website;
    final Map<String,String> cache=new LinkedHashMap<>();
    final Map<Integer,TextView> progress=new HashMap<>();
    final Runnable tick=new Runnable(){
        public void run(){
            for(int id:progress.keySet()){
                TextView v=progress.get(id);
                String state=p.getString("state"+id,"等待系统调度");
                v.setText(state);
                if(!HubJobs.busy.contains(id) && (!state.equals(v.getTag()) && (state.startsWith("失败")||state.equals("已完成")) || state.equals("已暂停") && Boolean.TRUE.equals(v.getTag(R.drawable.hub)))){
                    downloads();break;
                }
            }
            ui.postDelayed(this,900);
        }
    };
    int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
    GradientDrawable bg(int color,int radius){
        GradientDrawable g=new GradientDrawable();g.setColor(color);g.setCornerRadius(dp(radius));return g;
    }
    LinearLayout box(LinearLayout parent,boolean row){
        LinearLayout l=new LinearLayout(this);l.setOrientation(row?LinearLayout.HORIZONTAL:LinearLayout.VERTICAL);l.setGravity(Gravity.CENTER_VERTICAL);
        if(parent!=null)parent.addView(l,-1,-2);return l;
    }
    LinearLayout card(){
        LinearLayout l=box(body,false);l.setBackground(bg(CARD,16));int pad=dp(15);
        l.setPadding(pad,pad,pad,pad);((LinearLayout.LayoutParams)l.getLayoutParams()).bottomMargin=dp(12);return l;
    }
    TextView text(LinearLayout l,String s,int size,int color){
        TextView t=new TextView(this);t.setText(s);t.setTextColor(color);t.setTextSize(size);t.setLineSpacing(dp(2),1);
        t.setPadding(0,dp(3),0,dp(5));if(size>=18)t.setTypeface(Typeface.DEFAULT_BOLD);l.addView(t,-1,-2);return t;
    }
    void note(LinearLayout l,String s){text(l,s,13,MUTED);}
    void title(String s){text(body,s,24,FG).setPadding(0,dp(6),0,dp(16));}
    TextView button(LinearLayout l,String s,boolean primary,Runnable action){
        TextView t=text(l,s,14,primary?BG:BLUE);t.setGravity(Gravity.CENTER);t.setMinHeight(dp(46));
        t.setPadding(dp(6),dp(8),dp(6),dp(8));t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setBackground(bg(primary?MINT:0xff22374e,12));t.setFocusable(true);
        t.setOnClickListener(v->action.run());
        LinearLayout.LayoutParams lp=(LinearLayout.LayoutParams)t.getLayoutParams();
        if(l.getOrientation()==LinearLayout.HORIZONTAL){lp.width=0;lp.weight=1;lp.setMargins(dp(2),dp(5),dp(2),dp(5));}
        else lp.setMargins(0,dp(6),0,dp(3));
        return t;
    }
    void toast(String s){Toast.makeText(this,s,Toast.LENGTH_LONG).show();}
    void open(String url){
        try{startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse(url)));}
        catch(Exception e){toast("没有可用浏览器");}
    }
    String cpu(){
        return switch(Build.SUPPORTED_ABIS[0]){
            case "arm64-v8a" -> "Arm64"; case "armeabi-v7a" -> "Arm";
            case "x86_64" -> "X64"; case "x86" -> "X86"; default -> "Unknown";
        };
    }
    @Override public void onCreate(Bundle saved){
        super.onCreate(saved);p=HubJobs.prefs(this);
        LinearLayout root=box(null,false);root.setBackgroundColor(BG);
        root.setOnApplyWindowInsetsListener((v,i)->{v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),
            i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom());return i;});
        TextView brand=text(root,"◈   GitHub Hub     /     Android",16,MINT);
        brand.setPadding(dp(18),dp(14),0,dp(10));brand.setTypeface(Typeface.DEFAULT_BOLD);
        scroll=new ScrollView(this);root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        body=box(null,false);body.setPadding(dp(16),0,dp(16),dp(18));scroll.addView(body,-1,-2);
        nav=box(root,true);nav.setPadding(dp(10),dp(3),dp(10),dp(6));setContentView(root);
        tab=getIntent().getIntExtra("tab",0);
        if(saved!=null){
            category=saved.getString("category","全部"); online=saved.getBoolean("online");
            tab=saved.getInt("tab");current=saved.getString("repo","");section=saved.getString("section","");
            path=saved.getString("path","");query=saved.getString("query","");
        }
        if(current.isEmpty())home(tab);else repo(current,section);
    }
    @Override protected void onSaveInstanceState(Bundle b){
        super.onSaveInstanceState(b);b.putString("category",category);b.putBoolean("online",online);b.putInt("tab",tab);b.putString("repo",current);b.putString("section",section);
        b.putString("path",path);b.putString("query",query);
    }
    @Override protected void onResume(){super.onResume();ui.post(tick);}
    @Override protected void onPause(){ui.removeCallbacks(tick);super.onPause();}
    @Override protected void onDestroy(){generation++;pool.shutdownNow();super.onDestroy();}
    @Override public void onBackPressed(){
        if(!current.isEmpty()){
            if(section.equals("网页源码") && !path.isEmpty() && website!=null){
                int slash=path.lastIndexOf('/');
                webTree(website,slash<0?"":path.substring(0,slash),false);
            }else if(section.equals("源码")&&!path.isEmpty()){
                int slash=path.lastIndexOf('/');path=slash<0?"":path.substring(0,slash);repo(current,section);
            }else if(!section.equals("概览"))repo(current,"概览");
            else home(tab);
        } else if(tab!=0)home(0);else if(!query.isEmpty()){query="";home(0);}else super.onBackPressed();
    }
    void clear(){
        generation++;progress.clear();body.removeAllViews();nav.removeAllViews();scroll.scrollTo(0,0);
        String[] names={"发现","收藏","下载","设置"};
        for(int i=0;i<4;i++){int j=i;button(nav,names[i],tab==i,()->{if(j==0){query="";online=false;category="全部";}home(j);});}
    }
    void home(int t){
        current="";section="";path="";tab=t;
        if(t==0)discover();else if(t==1)library();else if(t==2)downloads();else settings();
    }
    interface Render<T>{void accept(T result)throws Exception;}
    <T> void load(Callable<T> read,Render<T> render){
        int request=generation;
        TextView msg=text(body,"正在加载…",14,MUTED);
        pool.execute(()->{
            try{
                T result=read.call();
                ui.post(()->{if(request==generation)try{msg.setVisibility(View.GONE);render.accept(result);}
                    catch(Exception e){msg.setVisibility(View.VISIBLE);msg.setText(getString(R.string.parse_failure,e.getMessage()));}});
            }catch(Exception e){ui.post(()->{
                if(request!=generation)return;
                String reason=e instanceof java.net.UnknownHostException?"网络无法解析 GitHub 地址，请检查联网状态与 DNS":
                    e instanceof java.net.SocketTimeoutException?"连接 GitHub 超时，请稍后重试":e.getMessage();
                msg.setText(getString(R.string.load_failure,reason));
                TextView retry=button(body,"重新尝试",false,()->{});
                retry.setOnClickListener(v->{body.removeView(msg);body.removeView(retry);load(read,render);});
            });}
        });
    }
    void api(String key,Render<String> render){
        if(cache.containsKey(key))try{render.accept(cache.get(key));return;}catch(Exception ignored){cache.remove(key);}
        load(()->GitHub.get(key),s->{
            if(s.length()<250000){if(cache.size()>=16)cache.remove(cache.keySet().iterator().next());cache.put(key,s);}
            render.accept(s);
        });
    }
    boolean online;
    String category="全部";
    String localVersion(String id){
        if(id.equals("-"))return "";
        try{return "已安装  "+getPackageManager().getPackageInfo(id,0).versionName;}
        catch(PackageManager.NameNotFoundException e){return "";}
    }
    void curated(){
        HorizontalScrollView strip=new HorizontalScrollView(this);
        strip.setHorizontalScrollBarEnabled(false);
        body.addView(strip,-1,-2);
        LinearLayout filters=box(null,true);
        strip.addView(filters);
        for(String name:new String[]{"全部","工具","阅读","效率","影音"}){
            TextView chip=button(filters,name,category.equals(name),()->{category=name;discover();});
            chip.setLayoutParams(new LinearLayout.LayoutParams(dp(64),dp(44)));
        }
        String pinned=p.getString("pinned","");
        List<String[]> apps=PhoneCatalog.select(category,query,pinned);
        text(body,"安卓精选   ·   "+apps.size()+" 款",18,FG);
        if(apps.isEmpty())note(body,"精选中未匹配，点击上方「在线搜索」查找更多仓库。");
        for(String[] a:apps){
            String name=a[0],repo=a[1];
            LinearLayout c=card();
            boolean top=pinned.equals(repo);
            if(top)c.setBackground(bg(0xff17434b,16));
            String installed=localVersion(a[4]);
            text(c,(top?"★  ":"")+name,19,FG);
            text(c,a[2]+"   /   "+a[3],14,MUTED);
            if(!installed.isEmpty())text(c,installed,13,MINT);
            if(p.contains("new:"+repo))text(c,"新版本  "+p.getString("new:"+repo,""),14,MINT);
            LinearLayout actions=box(c,true);
            button(actions,"详情",false,()->repo(repo,"概览"));
            button(actions,top?"取消置顶":"置顶",false,()->{p.edit().putString("pinned",top?"":repo).apply();discover();});
            button(actions,installed.isEmpty()?"获取 APK":"检查版本",true,()->repo(repo,"发布"));
        }
    }
    void discover(){
        clear();title("软件商店");
        EditText search=new EditText(this);search.setHint("关键词或 owner/repo");search.setHintTextColor(MUTED);
        search.setText(query);search.setSingleLine();search.setTextSize(15);search.setTextColor(FG);
        search.setBackground(bg(CARD,13));search.setPadding(dp(14),0,dp(12),0);
        search.setImeOptions(EditorInfo.IME_ACTION_SEARCH);body.addView(search,-1,dp(50));
        Runnable submit=()->{
            String s=search.getText().toString().trim().replace("https://github.com/","").replaceAll("/+$","");
            getSystemService(InputMethodManager.class).hideSoftInputFromWindow(search.getWindowToken(),0);
            if(GitHub.repo(s)){repo(s,"概览");return;}
            query=s;category="全部";online=false;discover();
        };
        search.setOnEditorActionListener((v,a,e)->{submit.run();return true;});
        LinearLayout row=box(body,true);button(row,"精选 / 打开",!online,submit);
        button(row,"在线搜索",online,()->{query=search.getText().toString().trim();online=true;discover();});
        if(!online){curated();return;}
        if(query.isEmpty()){
            text(body,"快速访问",18,FG);
            LinearLayout links=box(body,true);
            button(links,"栖读 · Android",false,()->repo("George01230123/QiduReader-Android","概览"));
            button(links,"GitHub Hub",false,()->repo("George01230123/github-hub","概览"));
        }
        text(body,query.isEmpty()?"近期活跃 · 高星项目":"搜索结果",18,FG);
        String q=query.isEmpty()?"topic:android archived:false pushed:>="+java.time.LocalDate.now().minusDays(90):query;
        try{
            api("search/repositories?per_page=20&q="+GitHub.enc(q)+(query.isEmpty()?"&sort=stars&order=desc":""),s->{
                JSONArray results=new JSONObject(s).getJSONArray("items");
                if(results.length()==0)note(body,"未找到匹配仓库");
                for(int i=0;i<results.length();i++){
                    JSONObject r=results.getJSONObject(i);
                    String name=r.getString("full_name");LinearLayout c=card();
                    text(c,name,17,FG).setTypeface(Typeface.DEFAULT_BOLD);
                    if(!r.isNull("description"))note(c,r.optString("description"));
                    text(c,"★ "+r.optInt("stargazers_count")+"    "+r.optString("language",""),13,MINT);
                    c.setOnClickListener(v->repo(name,"概览"));
                }
            });
        }catch(Exception e){toast(e.getMessage());}
    }
    void repo(String name,String page){
        if(!GitHub.repo(name)){toast("仓库名称无效");return;}
        if(!name.equals(current)){path="";website=null;}
        current=name;section=page;clear();
        text(body,name,20,FG);
        LinearLayout row=box(body,true);
        for(String label:new String[]{"概览","README","发布","源码"})
            button(row,label,label.equals(page),()->{if(label.equals("源码"))path="";repo(name,label);});
        String base="repos/"+name;
        switch(page){
            case "概览" -> {
                LinearLayout actions=box(body,true);
                String key="star:"+name;
                button(actions,p.contains(key)?"取消收藏":"收藏",false,()->{
                    if(p.contains(key))p.edit().remove(key).apply();else p.edit().putBoolean(key,true).apply();
                    repo(name,page);
                });
                button(actions,p.contains("watch:"+name)?"取消提醒":"订阅更新",false,()->watch(name));
                button(body,"打开 GitHub 原页",false,()->open(WEB+name));
                api(base,s->{JSONObject r=new JSONObject(s);LinearLayout c=card();
                    text(c,r.optString("description","暂无简介"),16,FG);
                    note(c,"★ "+r.optInt("stargazers_count")+"   Fork "+r.optInt("forks_count")+"   "+r.optString("language",""));
                    note(c,"默认分支  "+r.optString("default_branch")+"   ·   "+r.optString("pushed_at",""));
                    if(r.optJSONObject("license")!=null)note(c,r.getJSONObject("license").optString("name"));
                });
            }
            case "README" -> {
                button(body,"从公开网页读取 README",false,()->{
                    clear();title("README");
                    button(body,"‹ 返回仓库",false,()->repo(name,"概览"));
                    load(()->new PublicTree(name).readme(),s->text(card(),s,14,FG).setTextIsSelectable(true));
                });
                api(base+"/readme",s->content(new JSONObject(s)));
            }
            case "网页源码" -> {path="";repo(name,"源码");}
            case "源码" -> {
                button(body,"从公开网页浏览源码",false,()->load(()->new PublicTree(name),tree->webTree(tree,"",false)));
                if(!path.isEmpty())button(body,"‹ 上一级    /"+path,false,this::onBackPressed);
                try{api(base+"/contents/"+GitHub.enc(path).replace("%2F","/"),this::tree);}
                catch(Exception e){toast(e.getMessage());}
            }
            case "发布" -> {
                button(body,"从 GitHub 网页读取最新正式版",false,()->repo(name,"网页发布"));
                note(body,"设备 "+cpu()+" · 根据文件名推断，安装前请核对来源");
                load(()->{
                    try{return new JSONObject().put("rows",new JSONArray(GitHub.get(base+"/releases?per_page=15")));}
                    catch(IOException e){
                        if(!String.valueOf(e.getMessage()).startsWith("GitHub 限流"))throw e;
                        return new JSONObject().put("web",true).put("rows",new JSONArray().put(WebRelease.latest(name)));
                    }
                },r->{
                    if(r.optBoolean("web"))note(body,"API 限流，已切换 GitHub 公开页");
                    releases(r.getJSONArray("rows"),r.optBoolean("web"));
                });
            }
            case "网页发布" -> {
                note(body,"公开网页 · 最新正式版 · "+cpu());
                load(()->WebRelease.latest(name),r->releases(new JSONArray().put(r),true));
            }
        }
    }
    void webTree(PublicTree tree,String folder,boolean file){
        website=tree;path=folder;section="网页源码";clear();
        text(body,tree.repo,18,FG);note(body,"公开源码 · "+tree.commit.substring(0,8)+"  /"+folder);
        button(body,folder.isEmpty()?"‹ 返回仓库":"‹ 上一级",false,this::onBackPressed);
        if(file)load(()->tree.raw(folder),src->{
            TextView t=text(card(),src,14,FG);t.setTypeface(Typeface.MONOSPACE);t.setTextIsSelectable(true);
        });
        else load(()->tree.list(folder),items->{
            for(int i=0;i<items.length();i++){
                JSONObject entry=items.getJSONObject(i);
                boolean dir=entry.getString("contentType").equals("directory");
                String next=entry.getString("path");
                button(body,(dir?"▸  ":"    ")+entry.getString("name"),false,()->webTree(tree,next,!dir))
                    .setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
            }
        });
    }
    void content(JSONObject file)throws Exception{
        if(!"base64".equals(file.optString("encoding")) || file.optLong("size")>512000){
            note(body,"文件过大或不支持预览");return;
        }
        String src=new String(android.util.Base64.decode(file.getString("content"),0),java.nio.charset.StandardCharsets.UTF_8);
        if(src.indexOf(0)>=0){note(body,"二进制文件无法预览");return;}
        TextView t=text(card(),src,14,FG);t.setTextIsSelectable(true);
        if(section.equals("源码"))t.setTypeface(Typeface.MONOSPACE);
    }
    void tree(String json)throws Exception{
        if(json.trim().startsWith("{")){content(new JSONObject(json));return;}
        JSONArray files=new JSONArray(json);
        for(int i=0;i<files.length();i++){
            JSONObject f=files.getJSONObject(i);String next=f.getString("path");
            button(body,("dir".equals(f.getString("type"))?"▸  ":"    ")+f.getString("name"),false,()->{
                path=next;repo(current,"源码");
            }).setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
        }
    }
    void releases(JSONArray arr,boolean web)throws Exception{
        if(arr.length()==0)note(body,"暂无公开版本");
        String pick=null,best="";
        for(int i=0;i<arr.length();i++){
            JSONObject r=arr.getJSONObject(i);
            String date=web?"latest":r.isNull("published_at")?"":r.optString("published_at","");
            JSONArray files=r.getJSONArray("assets");
            for(int j=0;j<files.length();j++){
                JSONObject a=files.getJSONObject(j);
                String name=a.getString("name");
                if(name.toLowerCase(Locale.ROOT).endsWith(".apk") && date.compareTo(best)>0 &&
                    ApkRules.Eligible(r.optBoolean("draft"),r.optBoolean("prerelease"),!date.isEmpty(),ApkRules.Assess(name,cpu()))){
                    pick=a.getString("browser_download_url");best=date;
                }
            }
        }
        for(int i=0;i<arr.length();i++){
            JSONObject r=arr.getJSONObject(i);String tag=r.getString("tag_name");
            LinearLayout c=card();
            text(c,tag+"  ·  "+(r.optBoolean("draft")?"草稿":r.optBoolean("prerelease")?"预发布":"正式版"),18,FG);
            String desc=r.optString("body","");
            if(!desc.isEmpty()){
                TextView t=text(c,desc,13,MUTED);t.setMaxLines(4);t.setEllipsize(TextUtils.TruncateAt.END);
                t.setOnClickListener(v->t.setMaxLines(t.getMaxLines()==4?Integer.MAX_VALUE:4));
            }
            JSONArray files=r.getJSONArray("assets");int count=0;
            for(int j=0;j<files.length();j++){
                JSONObject a=files.getJSONObject(j);String name=a.getString("name"),url=a.getString("browser_download_url");
                if(!name.toLowerCase(Locale.ROOT).endsWith(".apk"))continue;
                count++;
                String reason=ApkRules.Assess(name,cpu());
                text(c,name,15,FG).setTypeface(Typeface.DEFAULT_BOLD);
                text(c,(url.equals(pick)?"推荐 · ":ApkRules.Matches(reason)?"匹配 · ":"请核对 · ")+reason,13,url.equals(pick)?MINT:MUTED);
                button(c,"审阅 APK 下载",url.equals(pick),()->review(a,tag));
            }
            if(count==0)note(c,"该版本没有独立 APK");
            String source=WEB+current+"/releases/tag/"+tag;
            button(c,"全部附件与说明 ("+files.length()+")",false,()->open(source));
        }
    }
    void review(JSONObject a,String tag){
        String name=a.optString("name"),url=a.optString("browser_download_url"),repo=current;
        if(!url.startsWith(WEB+repo+"/releases/download/") || !GitHub.safe(HttpUrl.parse(url))){toast("来源不匹配");return;}
        String digest=(a.isNull("digest")?"":a.optString("digest","")).replaceFirst("^sha256:","");
        if(!digest.isEmpty()&&!digest.matches("[A-Fa-f0-9]{64}")){toast("无法识别资源摘要");return;}
        load(()->{
            long len=a.optLong("size");
            if(len==0)try(Response r=GitHub.download(url,0,"")){
                if(r.code()!=200)throw new IOException("下载源返回 "+r.code());
                len=r.body().contentLength();
            }
            if(len<=0)throw new IOException("无法确认文件大小");
            return new JSONObject().put("repo",repo).put("assetId",a.optLong("id")).put("name",name).put("url",url).put("size",len).put("digest",digest).put("tag",tag);
        },job->{
            CheckBox wifi=new CheckBox(this);wifi.setText(R.string.wifi_only);wifi.setChecked(p.getBoolean("wifi",true));
            new AlertDialog.Builder(this).setTitle("确认加入下载队列").setMessage(repo+"  ·  "+tag+"\n"+name+"\n"+
                job.getLong("size")+" 字节\n"+ApkRules.Assess(name,cpu())+"\n\n"+url+"\n\n"+
                (digest.isEmpty()?"无发布摘要，仅记录本地哈希":"SHA-256\n"+digest)+"\n\n保存至应用私有目录，不自动安装。")
                .setView(wifi).setNegativeButton("取消",null).setPositiveButton("下载",(d,b)->{
                    for(int n=p.getInt("seq",100);n>100;n--){
                        try{
                            JSONObject old=new JSONObject(p.getString("job"+n,"{}"));
                            if(url.equals(old.optString("url"))&&digest.equals(old.optString("digest"))){
                                toast("已有同一附件，请在下载管理继续");home(2);return;
                            }
                        }catch(JSONException ignored){}
                    }
                    int id=p.getInt("seq",100)+1;
                    if(!p.edit().putInt("seq",id).putString("job"+id,job.toString()).putBoolean("wifi"+id,wifi.isChecked()).commit()){
                        toast("无法保存下载任务");return;
                    }
                    schedule(id);home(2);
                }).show();
        });
    }
    void schedule(int id){
        try{
            p.edit().putString("state"+id,"等待网络或系统调度").putInt("tries"+id,0).apply();
            HubJobs.schedule(this,id);
        }catch(Exception e){p.edit().putString("state"+id,"失败 · "+e.getMessage()).apply();}
    }
    void downloads(){
        clear();title("下载管理");
        note(body,"后台传输由系统调度。服务器支持强 ETag 时续传，否则从头下载。");
        for(int id=p.getInt("seq",100);id>100;id--){
            if(!p.contains("job"+id))continue;
            try{task(id,new JSONObject(p.getString("job"+id,"")));}
            catch(Exception e){note(body,"无法读取任务 "+id);}
        }
        if(progress.isEmpty())text(card(),"暂无任务。打开仓库的「发布」查看 APK。",15,FG);
    }
    void task(int id,JSONObject a)throws Exception{
        LinearLayout c=card();text(c,a.getString("name"),17,FG);
        note(c,a.getString("repo")+" · "+a.getString("tag")+"\n"+(p.getBoolean("wifi"+id,true)?"仅非计费网络":"允许移动网络"));
        String state=p.getString("state"+id,"等待系统调度");
        if(!HubJobs.busy.contains(id) && HubJobs.scheduler(this).getPendingJob(id)==null &&
            !p.contains("hash"+id) && !state.startsWith("失败") && !state.equals("已暂停")){
            state="已暂停";p.edit().putString("state"+id,state).apply();
        }
        TextView status=text(c,state,14,MINT);status.setTag(state);status.setTag(R.drawable.hub,HubJobs.busy.contains(id));progress.put(id,status);
        boolean done=p.contains("hash"+id);
        if(done){
            note(c,a.optString("digest","").isEmpty()?"仅计算本地 SHA-256":"已匹配发布页 SHA-256");
            button(c,"查看详情并请求安装",true,()->install(id,a));
        }else if(!HubJobs.busy.contains(id) && HubJobs.scheduler(this).getPendingJob(id)==null){
            button(c,"恢复 / 重试",true,()->{schedule(id);downloads();});
        }else button(c,"暂停",false,()->{
            HubJobs.stop(this,id);p.edit().putString("state"+id,"已暂停").apply();downloads();
        });
        if(!done) button(c,p.getBoolean("wifi"+id,true)?"改为允许移动网络":"改为仅非计费网络",false,()->{
            if(HubJobs.busy.contains(id)){toast("请先暂停任务");return;}
            p.edit().putBoolean("wifi"+id,!p.getBoolean("wifi"+id,true)).apply();schedule(id);downloads();
        });
        button(c,"移除任务与文件",false,()->new AlertDialog.Builder(this).setTitle("移除此任务及其下载文件？")
            .setNegativeButton("取消",null).setPositiveButton("移除",(d,b)->{
                if(HubJobs.busy.contains(id)){toast("请先暂停，等待写入结束");return;}
                HubJobs.stop(this,id);File f=HubJobs.file(this,id);
                for(String suffix:new String[]{"",".part",".etag"}){
                    File part=new File(f+suffix);if(part.exists()&&!part.delete()){toast("文件清理失败");return;}
                }
                SharedPreferences.Editor edit=p.edit();
                for(String key:new String[]{"job","hash","wifi","tries","state"}) edit.remove(key+id);
                edit.apply();downloads();
            }).show());
    }
    void install(int id,JSONObject a){
        load(()->{
            File f=HubJobs.file(this,id);
            String sha=Transfer.verify(f,a.getLong("size"),p.getString("hash"+id,""));
            PackageInfo info=getPackageManager().getPackageArchiveInfo(f.getPath(),PackageManager.GET_SIGNATURES);
            if(info==null || info.signatures==null || info.signatures.length==0)throw new IOException("无法识别已签名的 APK");
            return info.packageName+"  ·  "+info.versionName+"\n来源  "+a.getString("repo")+"\n"+a.getString("name")+
                "\n\nSHA-256\n"+sha+"\n\n文件哈希不等同于发布者身份验证。确认后交给系统安装器。";
        },message->new AlertDialog.Builder(this).setTitle("审阅安装包").setMessage(message).setNegativeButton("取消",null)
            .setPositiveButton("交给系统",(d,b)->{
                try{
                    if(!getPackageManager().canRequestPackageInstalls()){
                        toast("如信任此来源，请在系统设置授权，然后返回重新确认");
                        startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,Uri.parse("package:"+getPackageName())));return;
                    }
                    Uri uri=Uri.parse("content://"+getPackageName()+".files/"+id);
                    startActivity(new Intent(Intent.ACTION_VIEW).setDataAndType(uri,"application/vnd.android.package-archive")
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION));
                }catch(Exception e){toast("系统无法处理安装请求："+e.getMessage());}
            }).show());
    }
    void notifications(){
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"},2);
        else startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE,getPackageName()));
    }
    void watch(String name){
        String key="watch:"+name;
        if(p.contains(key)){
            p.edit().remove(key).remove("new:"+name).apply();
            if(p.getAll().keySet().stream().noneMatch(k->k.startsWith("watch:")))HubJobs.stop(this,HubJobs.WATCH);
            repo(name,"概览");return;
        }
        load(()->GitHub.latestTag(name),tag->{
            p.edit().putString(key,tag).putBoolean("star:"+name,true).apply();
            HubJobs.schedule(this,HubJobs.WATCH);toast("已订阅 · "+tag);repo(name,"概览");
            if(Build.VERSION.SDK_INT>=33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=PackageManager.PERMISSION_GRANTED)notifications();
        });
    }
    void library(){
        clear();title("收藏与更新");
        note(body,"约每 6 小时检查已订阅仓库的正式版。仅提醒，不自动下载。");
        button(body,"立即检查更新",true,()->load(()->HubJobs.check(this),s->{p.edit().putString("watchResult",s).apply();library();}));
        note(body,p.getString("watchResult",""));
        TreeSet<String> names=new TreeSet<>();
        for(String k:p.getAll().keySet())if(k.startsWith("star:")||k.startsWith("watch:"))names.add(k.substring(k.indexOf(':')+1));
        if(names.isEmpty())note(card(),"打开仓库概览，点击收藏或订阅更新。");
        for(String name:names){
            LinearLayout c=card();text(c,name,17,FG);
            if(p.contains("watch:"+name))note(c,"已订阅 · "+p.getString("watch:"+name,""));
            if(p.contains("new:"+name)){
                String tag=p.getString("new:"+name,"");
                button(c,"查看新版本 "+tag,true,()->{
                    p.edit().putString("watch:"+name,tag).remove("new:"+name).apply();cache.clear();repo(name,"发布");
                });
            }
            button(c,"打开仓库",false,()->repo(name,"概览"));
        }
    }
    void settings(){
        clear();title("设置");
        LinearLayout c=card();text(c,"下载与通知",18,FG);
        CheckBox wifi=new CheckBox(this);wifi.setText("新任务默认仅使用非计费网络");wifi.setChecked(p.getBoolean("wifi",true));
        wifi.setOnCheckedChangeListener((v,b)->p.edit().putBoolean("wifi",b).apply());c.addView(wifi);
        button(c,"管理系统通知",false,this::notifications);
        button(c,"清空本次浏览缓存",false,()->{cache.clear();toast("已清空");});
        LinearLayout info=card();text(info,"GitHub Hub   /   0.13.5",18,MINT);
        note(info,"Android "+Build.VERSION.RELEASE+" · "+Build.SUPPORTED_ABIS[0]+"\n公开仓库模式，不收集 Token。收藏、订阅和下载文件仅保存在本机。卸载会清除这些数据。");
        button(info,"项目主页",false,()->open(WEB+"George01230123/github-hub"));
    }
}


