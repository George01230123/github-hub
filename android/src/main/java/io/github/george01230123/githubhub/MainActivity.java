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
    static final int BG=0xfffaf8f3,CARD=0xfff0ede6,FG=0xff211f1c,MUTED=0xff69645d,RED=0xffb52c24,LINE=0xffdcd7ce;
    static final String WEB="https://github.com/";
    final Handler ui=new Handler(Looper.getMainLooper());
    final ExecutorService pool=Executors.newFixedThreadPool(3);
    SharedPreferences p;
    JSONObject stats=new JSONObject();
    String asOf="";
    long syncStamp;
    boolean syncing;
    List<String[]> directory=PhoneCatalog.featured("全部","","");
    List<String[]> filtered(String group,String query,String pin){
        List<String[]> list=new ArrayList<>();
        String cutoff=java.time.LocalDate.now().minusDays(30).toString();
        for(String[] a:directory){
            if(group.equals("新上架")){
                if(!stats.has(a[1])||stats.optJSONObject(a[1]).optString("added").compareTo(cutoff)<0)continue;
            }else if(!PhoneCatalog.belongs(a,group))continue;
            if(!String.join("|",a).toLowerCase(Locale.ROOT).contains(query.trim().toLowerCase(Locale.ROOT)))continue;
            if(pin.equals(a[1]))list.add(0,a);else list.add(a);
        }
        if(group.equals("新上架"))list.sort(Comparator.comparing((String[] a)->stats.optJSONObject(a[1]).optString("added")).reversed());
        return list;
    }
    void applyFeed(){
        long stamp=p.getLong("catalogSync",0);
        if(stamp==0||syncStamp==stamp)return;
        try{
            JSONObject data=DailyCatalog.parse(p.getString("catalogData",""),asOf);
            JSONObject rows=data.getJSONObject("rows");
            List<String[]> next=new ArrayList<>();
            Set<String> known=new HashSet<>();
            for(String[] a:PhoneCatalog.select("全部","","")){
                if(PhoneCatalog.byAuthor(a[1])){
                    if(stats.has(a[1]))rows.put(a[1],stats.get(a[1]));
                }else if(rows.has(a[1])){next.add(a);known.add(a[1]);}
            }
            for(Iterator<String> it=rows.keys();it.hasNext();){
                String repo=it.next();
                if(known.contains(repo)||PhoneCatalog.byAuthor(repo))continue;
                JSONArray values=rows.getJSONObject(repo).getJSONArray("app");
                String[] a=new String[5];for(int i=0;i<5;i++)a[i]=values.getString(i);
                next.add(a);packageIds.put(repo,a[4]);
            }
            directory=next;stats=rows;asOf=data.getString("date");syncStamp=stamp;
        }catch(Exception ignored){/* Retain the last usable directory. */}
    }
    void syncFeed(boolean manual){
        if(syncing||(!manual&&!DailyCatalog.due(p)))return;
        syncing=true;
        if(manual)settings();
        pool.execute(()->{
            boolean ok;
            try{DailyCatalog.sync(this,manual);ok=true;}catch(Exception e){ok=false;}
            boolean success=ok;
            ui.post(()->{
                if(isDestroyed())return;
                syncing=false;applyFeed();
                if(manual)toast(success?"目录已同步 · "+directory.size()+" 款":"同步失败，继续使用本地目录");
                if(!current.isEmpty()||(tab==0&&(searching||online)))return;
                if(tab==3||tab==0||tab==4){
                    int pos=scroll.getScrollY();home(tab);scroll.post(()->scroll.scrollTo(0,pos));
                }
            });
        });
    }
    int order;
    final String[] sorts={"默认推荐","星标最多","下载最多","最近发布","GitHub 热门项目"};
    void chooseSort(){
        new AlertDialog.Builder(this).setTitle("精选排序").setItems(sorts,(dialog,i)->{
            online=i==4;order=online?0:i;query="";searching=false;discover();
        }).show();
    }
    static String compact(long n){
        if(n<0)return "—";
        if(n<1000)return Long.toString(n);
        double unit=n>=1000000?1000000d:1000d;
        return String.format(Locale.ROOT,"%.1f",Math.floor(n*10d/unit)/10d).replaceFirst("[.]0$","")+(unit==1000?"k":"M");
    }
    static String age(String date){
        try{
            long hours=Math.max(0,java.time.Duration.between(java.time.Instant.parse(date),java.time.Instant.now()).toHours());
            if(hours==0)return "刚刚";
            if(hours<24)return hours+" 小时前";
            if(hours<720)return hours/24+" 天前";
            return date.substring(0,10);
        }catch(Exception e){return "未知";}
    }
    long score(String repo){
        JSONObject r=stats.optJSONObject(repo);
        if(r==null)return -1;
        int sort=tab==4?rankOrder:order;
        if(sort==3){
            try{return java.time.Instant.parse(r.optString("published")).getEpochSecond();}
            catch(Exception ignored){return -1;}
        }
        return r.optLong(sort==1?"stars":"downloads",-1);
    }
    void metrics(LinearLayout parent,JSONObject r){
        LinearLayout line=box(parent,true);
        TextView stars=text(line,"★ "+compact(r.optLong("stars",-1)),13,RED);
        stars.setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
        stars.setContentDescription("星标 "+r.optLong("stars"));
        TextView downloads=text(line,"↓ "+compact(r.optLong("downloads",-1)),13,FG);
        downloads.setContentDescription("附件下载 "+r.optLong("downloads")+" 次");
        downloads.setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
        downloads.setPadding(dp(18),dp(3),dp(12),dp(5));
        TextView time=text(line,(order==3?"发布 ":"推送 ")+age(r.optString(order==3?"published":"pushed")),12,MUTED);
        fill(time);time.setGravity(Gravity.END);
    }
    LinearLayout body,nav;
    ScrollView scroll;
    int tab;volatile int generation;
    String current="",query="",path="",section="";
    PublicTree website;
    final Map<String,String> cache=new LinkedHashMap<>();
    final Map<Integer,TextView> progress=new HashMap<>();
    final Runnable tick=new Runnable(){
        public void run(){
            for(int id:progress.keySet()){
                TextView v=progress.get(id);
                String state=p.getString("state"+id,"等待系统调度");
                if(!state.contentEquals(v.getText()))v.setText(state);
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
        LinearLayout l=box(body,false);l.setBackground(bg(CARD,8));int pad=dp(15);
        l.setPadding(pad,pad,pad,pad);((LinearLayout.LayoutParams)l.getLayoutParams()).bottomMargin=dp(12);return l;
    }
    TextView text(LinearLayout l,String s,int size,int color){
        TextView t=new TextView(this);t.setText(s);t.setTextColor(color);t.setTextSize(size);t.setLineSpacing(dp(2),1);
        t.setPadding(0,dp(3),0,dp(5));if(size>=18)t.setTypeface(Typeface.DEFAULT_BOLD);l.addView(t,-1,-2);return t;
    }
    void note(LinearLayout l,String s){text(l,s,13,MUTED);}
    void title(String s){text(body,s,24,FG).setPadding(0,dp(6),0,dp(16));}
    TextView button(LinearLayout l,String s,boolean primary,Runnable action){
        TextView t=text(l,s,14,primary?Color.WHITE:FG);t.setGravity(Gravity.CENTER);t.setMinHeight(dp(46));
        t.setPadding(dp(6),dp(8),dp(6),dp(8));t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setBackground(bg(primary?RED:0xffeae6de,7));t.setFocusable(true);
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
        for(String[] a:PhoneCatalog.select("全部","",""))packageIds.put(a[1],a[4]);
        try(Scanner input=new Scanner(getAssets().open("store.json"),"UTF-8")){
            JSONObject data=new JSONObject(input.useDelimiter("\\A").next());
            stats=data.getJSONObject("rows");asOf=data.getString("date");
        }catch(Exception ignored){/* Keep offline catalog usable without statistics. */}
        applyFeed();
        try{if(HubJobs.scheduler(this).getPendingJob(HubJobs.CATALOG)==null)HubJobs.schedule(this,HubJobs.CATALOG);}
        catch(Exception unavailable){toast("后台调度不可用，将在打开时检查目录");}
        LinearLayout root=box(null,false);root.setBackgroundColor(BG);
        root.setOnApplyWindowInsetsListener((v,i)->{v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),
            i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom());return i;});
        scroll=new ScrollView(this);root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        body=box(null,false);body.setPadding(dp(16),0,dp(16),dp(18));scroll.addView(body,-1,-2);
        rule(root,0);nav=box(root,true);nav.setPadding(dp(6),dp(4),dp(6),dp(4));setContentView(root);
        tab=getIntent().getIntExtra("tab",0);
        if(saved!=null){
            searching=saved.getBoolean("searching");listOffset=saved.getInt("offset");
            rankOrder=saved.getInt("rank",1);rankFilter=saved.getString("rankFilter","全部");libraryTab=saved.getInt("lib");order=saved.getInt("sort");category=saved.getString("category","全部"); online=saved.getBoolean("online");
            tab=saved.getInt("tab");current=saved.getString("repo","");section=saved.getString("section","");
            path=saved.getString("path","");query=saved.getString("query","");
        }
        if(current.isEmpty())home(tab);else repo(current,section);
    }
    @Override protected void onSaveInstanceState(Bundle b){
        super.onSaveInstanceState(b);b.putInt("rank",rankOrder);b.putString("rankFilter",rankFilter);b.putInt("lib",libraryTab);b.putInt("sort",order);b.putBoolean("searching",searching);b.putInt("offset",listOffset);b.putString("category",category);b.putBoolean("online",online);b.putInt("tab",tab);b.putString("repo",current);b.putString("section",section);
        b.putString("path",path);b.putString("query",query);
    }
    @Override protected void onResume(){super.onResume();ui.post(tick);
        long old=syncStamp;applyFeed();
        if(current.isEmpty()&&(tab==1||syncStamp!=old))home(tab);
        syncFeed(false);}
    @Override protected void onPause(){ui.removeCallbacks(tick);super.onPause();}
    @Override protected void onDestroy(){generation++;pictures.shutdownNow();mediaPool.shutdownNow();pool.shutdownNow();super.onDestroy();}
    @Override public void onBackPressed(){
        if(!current.isEmpty()){
            if(section.equals("网页源码") && !path.isEmpty() && website!=null){
                int slash=path.lastIndexOf('/');
                webTree(website,slash<0?"":path.substring(0,slash),false);
            }else if(section.equals("源码")&&!path.isEmpty()){
                int slash=path.lastIndexOf('/');path=slash<0?"":path.substring(0,slash);repo(current,section);
            }else if(!section.equals("概览"))repo(current,"概览");
            else {
                home(tab);
                int y=listOffset;
                scroll.post(()->scroll.scrollTo(0,y));
            }
        } else if(tab!=0)home(0);else if(searching||online||!query.isEmpty()){query="";searching=false;online=false;home(0);}else super.onBackPressed();
    }
    void clear(){
        generation++;progress.clear();body.removeAllViews();nav.removeAllViews();scroll.scrollTo(0,0);
        String[] names={"发现","应用库","下载","设置","排行榜"};
        int[] icons={R.drawable.ic_discover,R.drawable.ic_saved,R.drawable.ic_transfers,R.drawable.ic_preferences,R.drawable.ic_trend};
        for(int i:new int[]{0,4,1,2,3}){
            int index=i;
            int color=tab==i?RED:MUTED;
            TextView t=text(nav,names[i],12,color);fill(t);t.setGravity(Gravity.CENTER);
            t.setPadding(0,dp(6),0,dp(5));t.setCompoundDrawablePadding(dp(3));
            android.graphics.drawable.Drawable icon=getDrawable(icons[i]).mutate();icon.setTint(color);
            t.setCompoundDrawablesWithIntrinsicBounds(null,icon,null,null);
            t.setFocusable(true);t.setSelected(tab==i);
            t.setOnClickListener(v->{if(index==0){query="";online=false;searching=false;category="全部";}home(index);});
        }
    }
    void home(int t){
        current="";section="";path="";tab=t;
        if(t==4)ranking();else if(t==0)discover();else if(t==1)library();else if(t==2)downloads();else settings();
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
    boolean searching;
    int listOffset;
    int iconFor(String repo){
        switch(repo){
            case "localsend/localsend": return R.drawable.product_0;
            case "George01230123/QiduReader-Android": return R.drawable.product_1;
            case "George01230123/github-hub": return R.drawable.hub;
            case "TeamNewPipe/NewPipe": return R.drawable.product_3;
            case "FossifyOrg/Gallery": return R.drawable.product_4;
            case "Etar-Group/Etar-Calendar": return R.drawable.product_5;
            case "AntennaPod/AntennaPod": return R.drawable.product_6;
            case "gsantner/markor": return R.drawable.product_7;
            case "FossifyOrg/File-Manager": return R.drawable.product_8;
            case "FossifyOrg/Calendar": return R.drawable.product_9;
            case "foobnix/LibreraReader": return R.drawable.product_10;
            case "spacecowboy/Feeder": return R.drawable.product_11;
            case "organicmaps/organicmaps": return R.drawable.product_12;
            case "termux/termux-app": return R.drawable.product_13;
            case "tasks/tasks": return R.drawable.product_14;
            case "OxygenCobalt/Auxio": return R.drawable.product_15;
            default:return R.drawable.hub;
        }
    }
    final Map<String,String> packageIds=new ConcurrentHashMap<>();
    final android.util.LruCache<String,Bitmap> images=new android.util.LruCache<>(128);
    final ExecutorService pictures=Executors.newSingleThreadExecutor();
    Bitmap remotePicture(JSONObject media,int max){
        try{
            File path=DailyCatalog.picture(this,media);
            BitmapFactory.Options opts=new BitmapFactory.Options();opts.inJustDecodeBounds=true;
            BitmapFactory.decodeFile(path.toString(),opts);
            if(opts.outWidth<=0||opts.outHeight<=0||opts.outWidth>16000||opts.outHeight>16000)return null;
            opts.inJustDecodeBounds=false;opts.inSampleSize=1;
            while(Math.max(opts.outWidth,opts.outHeight)/opts.inSampleSize>max)opts.inSampleSize*=2;
            return BitmapFactory.decodeFile(path.toString(),opts);
        }catch(Exception ignored){return null;}
    }
    final ExecutorService mediaPool=Executors.newFixedThreadPool(3);
    Bitmap readPicture(String key,int max){
        BitmapFactory.Options options=new BitmapFactory.Options();
        String path="catalog/"+key;
        try{
            options.inJustDecodeBounds=true;
            try(InputStream input=getAssets().open(path)){BitmapFactory.decodeStream(input,null,options);}
            options.inJustDecodeBounds=false;
            options.inSampleSize=1;
            while(Math.max(options.outWidth,options.outHeight)/options.inSampleSize>max)options.inSampleSize*=2;
            try(InputStream input=getAssets().open(path)){return BitmapFactory.decodeStream(input,null,options);}
        }catch(IOException e){return null;}
    }
    void screenshot(String[] a){
        LinearLayout row=box(body,true);row.setPadding(0,dp(8),0,dp(10));
        ImageView preview=new ImageView(this);
        preview.setContentDescription("查看 "+a[0]+" 截图");
        preview.setScaleType(ImageView.ScaleType.FIT_CENTER);row.addView(preview,dp(108),dp(194));
        LinearLayout info=box(row,false);fill(info);info.setPadding(dp(14),0,0,0);
        text(info,a[2],13,RED);text(info,a[3],16,FG);
        TextView hint=text(info,"点按截图放大",13,MUTED);
        if(!a[4].equals("-")&&!a[4].equals(getPackageName())){
            TextView source=text(info,"F-Droid 资料 ↗",14,RED);source.setMinHeight(dp(46));
            source.setOnClickListener(v->open("https://f-droid.org/packages/"+(a[4].equals("com.foobnix.pdf.reader")?"com.foobnix.pro.pdf.reader":a[4])+"/"));
        }
        int request=generation;
        JSONObject remote=stats.has(a[1])?stats.optJSONObject(a[1]).optJSONObject("shot"):null;
        if(remote!=null)hint.setText("加载截图…");
        pictures.execute(()->{
            Bitmap bitmap=remote==null?readPicture(a[4]+".shot",2700):remotePicture(remote,2700);
            ui.post(()->{
                if(request!=generation)return;
                if(bitmap==null){hint.setText("截图暂不可用");preview.setVisibility(View.GONE);return;}
                hint.setText("点按截图放大");
                preview.setImageBitmap(bitmap);
                preview.setOnClickListener(v->{
                    Dialog dialog=new Dialog(this,android.R.style.Theme_Black_NoTitleBar_Fullscreen);
                    ImageView full=new ImageView(this);full.setImageBitmap(bitmap);
                    full.setContentDescription("关闭截图");full.setOnClickListener(x->dialog.dismiss());
                    dialog.setContentView(full);dialog.show();
                });
            });
        });
    }
    void appIcon(LinearLayout row,String repo,int size){
        ImageView i=new ImageView(this);
        int icon=iconFor(repo);
        i.setImageResource(icon);
        if(icon==R.drawable.hub&&!repo.equals("George01230123/github-hub")&&packageIds.containsKey(repo)){
            Bitmap cached=images.get(repo);
            if(cached!=null)i.setImageBitmap(cached);
            else{
                int request=generation;
                JSONObject remote=stats.has(repo)?stats.optJSONObject(repo).optJSONObject("icon"):null;
                if(remote!=null)i.setImageResource(R.drawable.ic_discover);
                (remote==null?pictures:mediaPool).execute(()->{
                    if(request!=generation)return;
                    Bitmap b=images.get(repo);
                    if(b==null)b=remote==null?readPicture(packageIds.get(repo)+".icon",256):remotePicture(remote,256);
                    if(b!=null){
                        images.put(repo,b);
                        ui.post(()->{if(request==generation)i.setImageBitmap(images.get(repo));});
                    }
                });
            }
        }
        i.setScaleType(ImageView.ScaleType.FIT_CENTER);
        i.setBackground(bg(0xffffffff,11));i.setClipToOutline(true);
        row.addView(i,dp(size),dp(size));
    }
    void rule(LinearLayout target,int indent){
        View line=new View(this);line.setBackgroundColor(LINE);
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,Math.max(1,dp(1)/2));
        lp.leftMargin=dp(indent);target.addView(line,lp);
    }
    void fill(View v){v.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));}
    void tool(LinearLayout row,int icon,String label,Runnable action){
        ImageButton b=new ImageButton(this);b.setImageResource(icon);b.setContentDescription(label);
        b.setBackgroundResource(android.R.drawable.list_selector_background);b.setOnClickListener(v->action.run());
        row.addView(b,dp(46),dp(48));
    }
    void link(LinearLayout row,String label,boolean active,Runnable perform){
        TextView t=text(row,label,15,active?RED:MUTED);
        t.setGravity(Gravity.CENTER);fill(t);t.setMinHeight(dp(46));t.setPadding(0,0,0,0);
        if(active)t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setOnClickListener(v->perform.run());t.setFocusable(true);
        if(active)t.setBackground(new android.graphics.drawable.LayerDrawable(new android.graphics.drawable.Drawable[]{
            new android.graphics.drawable.ColorDrawable(RED)}){
            @Override protected void onBoundsChange(Rect b){
                super.onBoundsChange(b);
                getDrawable(0).setBounds(b.centerX()-dp(12),b.bottom-dp(2),b.centerX()+dp(12),b.bottom);
            }
        });
    }
    void shopHeader(){
        LinearLayout row=box(body,true);
        row.setPadding(0,dp(6),0,dp(2));
        android.text.SpannableString logo=new android.text.SpannableString("GitHub Hub");
        logo.setSpan(new android.text.style.ForegroundColorSpan(RED),7,10,0);
        TextView brand=text(row,"",24,FG);brand.setText(logo);brand.setLetterSpacing(-0.035f);fill(brand);
        tool(row,R.drawable.ic_trend,"精选排序与热门项目",this::chooseSort);
        tool(row,searching?R.drawable.ic_close:R.drawable.ic_search,searching?"关闭搜索":"搜索",()->{
            searching=!searching;query="";online=false;discover();
        });
        if(!searching)return;
        EditText search=new EditText(this);search.setHint("软件名称、用途或 owner/repo");
        search.setHintTextColor(MUTED);search.setText(query);search.setSingleLine();search.setTextSize(15);search.setTextColor(FG);
        search.setBackground(bg(CARD,7));search.setPadding(dp(12),0,dp(12),0);
        search.setImeOptions(EditorInfo.IME_ACTION_SEARCH);body.addView(search,-1,dp(46));
        Runnable submit=()->{
            String s=search.getText().toString().trim().replace("https://github.com/","").replaceAll("/+$","");
            getSystemService(InputMethodManager.class).hideSoftInputFromWindow(search.getWindowToken(),0);
            if(GitHub.repo(s)){repo(s,"概览");return;}
            query=s;if(!category.equals("本作者项目"))category="全部";online=false;discover();
        };
        search.setOnEditorActionListener((v,a,e)->{submit.run();return true;});
        LinearLayout options=box(body,true);
        button(options,"搜索精选",!online,submit);
        button(options,"搜索 GitHub",online,()->{
            getSystemService(InputMethodManager.class).hideSoftInputFromWindow(search.getWindowToken(),0);
            query=search.getText().toString().trim();online=true;discover();
        });
        if(query.isEmpty()&&!online)search.post(()->{if(search.isAttachedToWindow()){
            search.requestFocus();getSystemService(InputMethodManager.class).showSoftInput(search,0);
        }});
    }
    void pin(String repo){
        boolean remove=p.getString("pinned","").equals(repo);
        SharedPreferences.Editor change=p.edit();
        if(remove)change.remove("pinned");else change.putString("pinned",repo);
        change.apply();listOffset=0;
    }
    int rankOrder=1,libraryTab;
    String rankFilter="全部";
    void categories(boolean rank){
        HorizontalScrollView strip=new HorizontalScrollView(this);
        strip.setHorizontalScrollBarEnabled(false);body.addView(strip,-1,-2);
        LinearLayout filters=box(null,true);strip.addView(filters,-2,-2);
        List<String> groups=new ArrayList<>(Arrays.asList(PhoneCatalog.GROUPS));
        if(!rank&&!filtered("新上架","","").isEmpty())groups.add(2,"新上架");
        for(String name:groups){
            if(rank&&name.equals("本作者项目"))continue;
            boolean selected=name.equals(rank?rankFilter:category);
            link(filters,name,selected,()->{
                if(rank){rankFilter=name;ranking();}else{category=name;discover();}
            });
            View v=filters.getChildAt(filters.getChildCount()-1);
            v.setLayoutParams(new LinearLayout.LayoutParams(dp(name.equals("本作者项目")?110:64),-2));
            if(selected)strip.post(()->strip.scrollTo(Math.max(0,v.getLeft()-dp(115)),0));
        }
        rule(body,0);
    }
    void ranking(){
        clear();title("排行榜");
        LinearLayout modes=box(body,true);
        for(int i=1;i<=3;i++){
            int mode=i;link(modes,sorts[i],rankOrder==i,()->{rankOrder=mode;ranking();});
        }
        categories(true);
        List<String[]> rows=filtered(rankFilter,"","");
        rows.sort((a,b)->Long.compare(score(b[1]),score(a[1])));
        note(body,"精选 "+rows.size()+" 款  ·  "+asOf+(rankOrder==2?"  ·  各平台附件合计":""));
        int rank=0;
        for(String[] a:rows){
            LinearLayout row=box(body,true);row.setPadding(0,dp(14),0,dp(14));
            TextView n=text(row,String.valueOf(++rank),16,rank<=3?RED:MUTED);
            n.setLayoutParams(new LinearLayout.LayoutParams(dp(32),-2));
            appIcon(row,a[1],38);
            LinearLayout info=box(row,false);fill(info);info.setPadding(dp(10),0,0,0);
            text(info,a[0],16,FG).setTypeface(Typeface.DEFAULT_BOLD);
            note(info,a[3]);
            JSONObject data=stats.optJSONObject(a[1]);
            String value=data==null?"—":rankOrder==3?age(data.optString("published")):(rankOrder==1?"★ ":"↓ ")+compact(score(a[1]));
            text(row,value,14,RED).setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
            row.setFocusable(true);row.setOnClickListener(v->repo(a[1],"概览"));rule(body,32);
        }
    }
    JSONArray authorList()throws Exception{
        try(Scanner input=new Scanner(getAssets().open("author.json"),"UTF-8")){
            return new JSONArray(input.useDelimiter("\\A").next());
        }
    }
    void authorProjects(){
        try{
            JSONArray built=authorList();
            JSONArray rows=new JSONArray(p.getString("authorRows",built.toString()));
            LinearLayout top=box(body,true);
            fill(text(top,PhoneCatalog.OWNER+"  ·  "+rows.length()+" 个公开项目",13,MUTED));
            TextView sync=text(top,"刷新",14,RED);
            sync.setLayoutParams(new LinearLayout.LayoutParams(dp(60),dp(48)));
            sync.setGravity(Gravity.CENTER);
            sync.setOnClickListener(v->load(()->{
                Map<String,JSONObject> defaults=new HashMap<>();
                for(int i=0;i<built.length();i++)defaults.put(built.getJSONObject(i).getString("name"),built.getJSONObject(i));
                JSONArray fresh=new JSONArray();
                for(int page=1;;page++){
                    JSONArray items=new JSONArray(GitHub.get("users/"+PhoneCatalog.OWNER+"/repos?type=owner&sort=pushed&per_page=100&page="+page));
                    for(int i=0;i<items.length();i++){
                        JSONObject r=items.getJSONObject(i);String name=r.getString("name");
                        if(r.optBoolean("private")||r.optBoolean("fork")||!PhoneCatalog.byAuthor(r.getString("full_name")))continue;
                        fresh.put(defaults.containsKey(name)?defaults.get(name):new JSONObject().put("name",name).put("title",name)
                            .put("description",r.isNull("description")?"暂无简介":r.getString("description"))
                            .put("platform",r.isNull("language")?"源码":r.optString("language")));
                    }
                    if(items.length()<100)break;
                }
                return fresh;
            },fresh->{p.edit().putString("authorRows",fresh.toString()).apply();discover();}));
            int found=0;
            for(int i=0;i<rows.length();i++){
                JSONObject r=rows.getJSONObject(i);
                String name=r.getString("name"),repo=PhoneCatalog.OWNER+"/"+name;
                if(!r.toString().toLowerCase(Locale.ROOT).contains(query.toLowerCase(Locale.ROOT)))continue;
                found++;
                LinearLayout item=box(body,false);item.setPadding(0,dp(9),0,dp(9));
                LinearLayout line=box(item,true);
                TextView heading=text(line,r.getString("title"),17,FG);heading.setTypeface(Typeface.DEFAULT_BOLD);fill(heading);
                text(line,r.getString("platform"),12,RED).setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
                note(item,r.getString("description"));rule(body,0);
                item.setFocusable(true);item.setOnClickListener(v->repo(repo,"概览"));
            }
            if(found==0)note(body,"未找到匹配的作者项目");
        }catch(Exception e){note(body,"作者项目读取失败");}
    }
    void curated(){
        categories(false);
        String pinned=p.getString("pinned","");
        if(category.equals("本作者项目")){authorProjects();return;}
        List<String[]> apps=filtered(category,query,pinned);
        if(category.equals("新上架"))note(body,"近 30 天收录 "+apps.size()+" 款 · 来自 F-Droid 和 GitHub");
        if(order==0&&query.isEmpty()&&category.equals("全部")&&!apps.isEmpty()){
            Map<String,Integer> interests=new HashMap<>();
            Set<String> history=new HashSet<>(),seen=new HashSet<>();
            if(p.getBoolean("personal",true)){
                for(String key:p.getAll().keySet())if(key.matches("hash[0-9]+")){
                    try{history.add(new JSONObject(p.getString("job"+key.substring(4),"{}")).getString("repo"));}
                    catch(JSONException ignored){}
                }
                for(String[] a:apps){
                    int weight=(history.contains(a[1])?3:0)+(p.contains("star:"+a[1])?2:0)+(p.contains("watch:"+a[1])?1:0);
                    if(weight>0){interests.merge(a[2],weight,Integer::sum);seen.add(a[1]);}
                }
            }
            for(String[] a:apps)if(!localVersion(a[4]).isEmpty()||a[1].equals(pinned))seen.add(a[1]);
            long day=java.time.LocalDate.now().toEpochDay();
            Map<String,Integer> scores=new HashMap<>();
            for(String[] a:apps)scores.put(a[1],DailyCatalog.relevance(a,interests,seen,stats.optJSONObject(a[1]),day));
            List<String[]> suggestions=new ArrayList<>(apps);
            suggestions.removeIf(a->seen.contains(a[1]));
            suggestions.sort(Comparator.comparingInt((String[] a)->scores.get(a[1])).reversed());
            if(!suggestions.isEmpty()){
                String[] pick=suggestions.get(0);
                if(!interests.isEmpty())apps.sort(Comparator.comparingInt((String[] a)->a[1].equals(pinned)?Integer.MAX_VALUE:scores.get(a[1])).reversed());
                LinearLayout feature=box(body,true);feature.setPadding(0,dp(9),0,dp(9));
                TextView heading=text(feature,interests.containsKey(pick[2])?pick[2]+"推荐":"今日推荐",13,RED);
                heading.setLayoutParams(new LinearLayout.LayoutParams(dp(75),-2));
                TextView label=text(feature,pick[0]+"  ·  "+pick[3],14,FG);
                label.setSingleLine();label.setEllipsize(TextUtils.TruncateAt.END);fill(label);
                text(feature,"›",17,MUTED).setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
                feature.setFocusable(true);feature.setOnClickListener(v->repo(pick[1],"概览"));
                rule(body,0);
                if(apps.indexOf(pick)<3&&!pick[1].equals(pinned)){apps.remove(pick);apps.add(Math.min(6,apps.size()),pick);}
            }
        }
        if(order!=0){
                apps.sort((a,b)->Long.compare(score(b[1]),score(a[1])));
                link(box(body,true),sorts[order]+"  ▾",false,this::chooseSort);
            }
            if(apps.isEmpty())note(body,"未找到匹配的软件，可试试搜索 GitHub。");
        for(String[] a:apps){
            String name=a[0],repo=a[1];
            LinearLayout item=box(body,false);
            LinearLayout row=box(item,true);
            row.setPadding(0,dp(13),0,dp(4));
            appIcon(row,repo,46);
            LinearLayout info=box(row,false);fill(info);
            info.setPadding(dp(13),0,dp(7),0);
            TextView label=text(info,name,17,FG);label.setTypeface(Typeface.DEFAULT_BOLD);
            label.setMaxLines(1);label.setEllipsize(TextUtils.TruncateAt.END);
            String installed=localVersion(a[4]);
            String sub=p.contains("new:"+repo)?"订阅上新 "+p.getString("new:"+repo,""):a[3];
            TextView desc=text(info,(pinned.equals(repo)?"置顶  ·  ":"")+sub,13,MUTED);
            desc.setMaxLines(1);desc.setEllipsize(TextUtils.TruncateAt.END);
            item.setFocusable(true);item.setBackgroundResource(android.R.drawable.list_selector_background);
            item.setOnClickListener(v->repo(repo,"概览"));
            item.setOnLongClickListener(v->{pin(repo);discover();return true;});
            TextView get=button(row,installed.isEmpty()?"获取":hasUpdate(a)?"更新":"版本",false,()->repo(repo,"发布"));
            get.setTextColor(RED);get.setBackground(bg(0xfff6e8df,7));get.setMinHeight(dp(35));
            get.setLayoutParams(new LinearLayout.LayoutParams(dp(60),-2));
            get.setContentDescription(name+(installed.isEmpty()?" 获取 APK":" 检查版本"));
            JSONObject data=stats.optJSONObject(repo);
            if(data!=null){
                TextView version=text(info,"@"+repo.split("/")[0]+"  ·  "+data.optString("tag"),12,MUTED);
                version.setSingleLine();version.setEllipsize(TextUtils.TruncateAt.END);
                metrics(item,data);
            }
            item.setPadding(0,0,0,dp(6));rule(body,0);
        }
        if(!asOf.isEmpty())note(body,"统计至 "+asOf+" · 下载量含 GitHub 各版本、各平台公开附件");
    }
    void discover(){
        clear();shopHeader();
        if(!online){curated();return;}
        if(!searching)button(body,"‹  返回精选",false,()->{online=false;discover();});
        text(body,query.isEmpty()?"近期活跃 · 高星项目":"搜索结果",18,FG);
        String q=query.isEmpty()?"topic:android archived:false pushed:>="+java.time.LocalDate.now().minusDays(90):query;
        try{
            api("search/repositories?per_page=20&q="+GitHub.enc(q)+(query.isEmpty()?"&sort=stars&order=desc":""),s->{
                JSONArray results=new JSONObject(s).getJSONArray("items");
                if(results.length()==0)note(body,"未找到匹配仓库");
                for(int i=0;i<results.length();i++){
                    JSONObject r=results.getJSONObject(i);
                    String name=r.getString("full_name");if(query.isEmpty()&&PhoneCatalog.byAuthor(name))continue;LinearLayout c=card();
                    text(c,name,17,FG).setTypeface(Typeface.DEFAULT_BOLD);
                    if(!r.isNull("description"))note(c,r.optString("description"));
                    text(c,"★ "+r.optInt("stargazers_count")+"    "+r.optString("language",""),13,RED);
                    c.setOnClickListener(v->repo(name,"概览"));
                }
            });
        }catch(Exception e){toast(e.getMessage());}
    }
    void repo(String name,String page){
        if(!GitHub.repo(name)){toast("仓库名称无效");return;}
        if(current.isEmpty())listOffset=scroll.getScrollY();
        if(!name.equals(current)){path="";website=null;}
        current=name;section=page;clear();
        LinearLayout bar=box(body,true);
        tool(bar,R.drawable.ic_back,"返回",this::onBackPressed);
        String[] local=(PhoneCatalog.byAuthor(name)?PhoneCatalog.select("全部","",""):directory).stream().filter(entry->entry[1].equalsIgnoreCase(name)).findFirst().orElse(null);
        String headline=local==null?name.substring(name.indexOf('/')+1):local[0];
        TextView title=text(bar,headline,19,FG);fill(title);title.setMaxLines(1);title.setEllipsize(TextUtils.TruncateAt.END);
        if(local!=null){
            TextView fav=text(bar,p.getString("pinned","").equals(local[1])?"取消置顶":"置顶",14,RED);
            fav.setLayoutParams(new LinearLayout.LayoutParams(-2,dp(48)));fav.setGravity(Gravity.CENTER);
            fav.setOnClickListener(v->{pin(local[1]);fav.setText(p.getString("pinned","").equals(local[1])?"取消置顶":"置顶");});
        }
        LinearLayout row=box(body,true);
        for(String label:new String[]{"概览","README","发布","源码"})
            link(row,label,label.equals(page)||page.equals("网页"+label),()->{if(label.equals("源码"))path="";repo(name,label);});
        rule(body,0);
        if(local!=null){
            LinearLayout identity=box(body,true);identity.setPadding(0,dp(17),0,dp(13));
            appIcon(identity,local[1],54);
            LinearLayout info=box(identity,false);fill(info);info.setPadding(dp(12),0,0,0);
            text(info,local[3],16,FG);note(info,name);
            String installed=localVersion(local[4]);if(!installed.isEmpty())text(info,installed,13,RED);
        }else note(body,name);
        String base="repos/"+name;
        switch(page){
            case "概览" -> {
                JSONObject data=stats.optJSONObject(name);
                if(data!=null){
                    metrics(body,data);
                    note(body,"正式版 "+data.optString("tag")+"  ·  "+data.optLong("downloads")+" 次附件下载");
                    note(body,"含各平台、各版本公开附件 · 统计至 "+asOf);
                }
                button(body,"查看版本与下载",true,()->repo(name,"发布"));
                if(local!=null)screenshot(local);
                LinearLayout actions=box(body,true);
                String key="star:"+name;
                button(actions,p.contains(key)?"取消收藏":"收藏",false,()->{
                    if(p.contains(key))p.edit().remove(key).apply();else p.edit().putBoolean(key,true).apply();
                    repo(name,page);
                });
                button(actions,p.contains("watch:"+name)?"取消提醒":"订阅更新",false,()->watch(name));
                button(body,"打开 GitHub 原页",false,()->open(WEB+name));
                Runnable readProject=()->api(base,s->{JSONObject r=new JSONObject(s);LinearLayout c=card();
                    text(c,r.optString("description","暂无简介"),16,FG);
                    note(c,"★ "+r.optInt("stargazers_count")+"   Fork "+r.optInt("forks_count")+"   "+r.optString("language",""));
                    note(c,"默认分支  "+r.optString("default_branch")+"   ·   "+r.optString("pushed_at",""));
                    if(r.optJSONObject("license")!=null)note(c,r.getJSONObject("license").optString("name"));
                });
                if(data==null)readProject.run();
                else{
                    note(body,"主要语言  "+data.optString("language")+"   ·   最近推送  "+age(data.optString("pushed")));
                    button(body,"联网查看仓库资料",false,readProject);
                }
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
                LinearLayout options=box(body,true);
                fill(text(options,"本机 "+cpu(),13,MUTED));
                link(options,"切换到公开页",false,()->repo(name,"网页发布"));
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
            JSONArray files=r.getJSONArray("assets");int count=0;
            for(int pass=0;pass<2;pass++)for(int j=0;j<files.length();j++){
                JSONObject a=files.getJSONObject(j);String name=a.getString("name");
                boolean recommended=a.optString("browser_download_url").equals(pick);
                if(!name.toLowerCase(Locale.ROOT).endsWith(".apk") || recommended!=(pass==0))continue;
                if(count++>0)rule(c,0);
                String reason=ApkRules.Assess(name,cpu());
                LinearLayout row=box(c,true),info=box(row,false);fill(info);
                row.setPadding(0,dp(8),0,dp(8));
                TextView file=text(info,name,14,FG);
                file.setMaxLines(2);file.setEllipsize(TextUtils.TruncateAt.MIDDLE);
                long bytes=a.optLong("size");
                String size=bytes>0?String.format(Locale.ROOT," · %.1f MB",bytes/1000000.0):"";
                text(info,(recommended?"推荐 · ":ApkRules.Matches(reason)?"":"请核对 · ")+reason,13,recommended?RED:MUTED);
                String counts=a.has("download_count")?"↓ "+compact(a.optLong("download_count")):"";
                if(!size.isEmpty()||!counts.isEmpty())text(info,counts.isEmpty()?size.substring(3):counts+size,12,MUTED);
                TextView action=text(row,"下载",14,recommended?Color.WHITE:RED);
                action.setLayoutParams(new LinearLayout.LayoutParams(dp(60),dp(36)));
                action.setGravity(Gravity.CENTER);action.setPadding(0,0,0,0);
                if(recommended)action.setBackground(bg(RED,7));
                row.setMinimumHeight(dp(52));row.setFocusable(true);
                row.setOnClickListener(v->review(a,tag));
            }
            if(count==0)note(c,"该版本没有独立 APK");
            String source=WEB+current+"/releases/tag/"+tag;
            String desc=r.isNull("body")?"":r.optString("body","").trim();
            LinearLayout links=box(c,true);
            if(!desc.isEmpty()){
                TextView notes=text(c,desc,13,MUTED);notes.setVisibility(View.GONE);
                link(links,"更新说明",false,()->notes.setVisibility(notes.getVisibility()==View.GONE?View.VISIBLE:View.GONE));
            }
            link(links,"全部附件 ("+files.length()+")",false,()->open(source));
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
        TextView status=text(c,state,14,RED);status.setTag(state);status.setTag(R.drawable.hub,HubJobs.busy.contains(id));progress.put(id,status);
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
            if(a.has("package")){
                  if(!info.packageName.equals(a.getString("package")))throw new IOException("包名与目标应用不一致");
                  PackageInfo old=getPackageManager().getPackageInfo(info.packageName,PackageManager.GET_SIGNATURES);
                  if(!Arrays.equals(old.signatures,info.signatures))throw new IOException("签名与已安装应用不一致，请使用原渠道更新");
                  if((Build.VERSION.SDK_INT>=28?info.getLongVersionCode():info.versionCode)<=
                      (Build.VERSION.SDK_INT>=28?old.getLongVersionCode():old.versionCode))throw new IOException("此安装包没有更高版本号");
              }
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
    String installedVersion(String[] a){
        return localVersion(a[4]).replaceFirst("^已安装  ","");
    }
    boolean hasUpdate(String[] a){
        String tag=p.getString("available:"+a[1],"");
        return !tag.equals(p.getString("ignore:"+a[1],""))&&PhoneCatalog.compareVersion(installedVersion(a),tag)==1;
    }
    boolean checking;
    void checkLibrary(){
        if(checking)return;
        List<String[]> installed=PhoneCatalog.select("全部","","");
        installed.removeIf(a->installedVersion(a).isEmpty());
        checking=true;library();
        pool.execute(()->{
            int failed=0;
            for(String[] a:installed){
                if(Thread.currentThread().isInterrupted())return;
                String name=a[1];
                try{
                    JSONObject release;
                    try{release=new JSONObject(GitHub.get("repos/"+name+"/releases/latest"));}
                    catch(IOException unavailable){release=WebRelease.latest(name);}
                    JSONArray files=release.getJSONArray("assets");
                    JSONObject selected=null;int best=0;boolean ambiguous=false;
                    boolean apk=false;
                    for(int i=0;i<files.length();i++){
                        String file=files.getJSONObject(i).getString("name");
                        if(!file.toLowerCase(Locale.ROOT).endsWith(".apk")||file.toLowerCase(Locale.ROOT).matches(".*(debug|unsigned|nightly).*"))continue;
                        String reason=ApkRules.Assess(file,cpu());
                        if(!ApkRules.Matches(reason)&&!reason.contains("未标明"))continue;
                        apk=true;
                        int quality=ApkRules.Matches(reason)?(reason.contains("通用")?2:3):1;
                        if(quality==best)ambiguous=true;
                        if(quality>best){best=quality;selected=files.getJSONObject(i);ambiguous=false;}
                    }
                    String tag=apk?release.getString("tag_name"):"";
                    SharedPreferences.Editor change=p.edit().putString("available:"+name,tag).remove("failed:"+name);
                    change.remove("candidate:"+name);
                    if(selected!=null&&!ambiguous){
                        JSONObject candidate=new JSONObject().put("tag",tag).put("repo",name).put("package",a[4])
                            .put("name",selected.getString("name")).put("url",selected.getString("browser_download_url"))
                            .put("size",selected.optLong("size")).put("assetId",selected.optLong("id"))
                            .put("digest",selected.isNull("digest")?"":selected.optString("digest").replaceFirst("^sha256:",""));
                        change.putString("candidate:"+name,candidate.toString());
                    }
                    change.apply();
                }catch(Exception e){failed++;p.edit().putBoolean("failed:"+name,true).apply();}
            }
            String summary;
            try{summary=HubJobs.check(this);}catch(Exception e){summary="订阅检查失败";}
            p.edit().putLong("lastLibrary",System.currentTimeMillis()).putString("watchResult",summary)
                .putInt("libraryErrors",failed).apply();
            ui.post(()->{checking=false;cache.clear();if(!isDestroyed()&&tab==1&&current.isEmpty())library();});
        });
    }
    void toggleIgnore(String name,String tag){
        SharedPreferences.Editor edit=p.edit();
        if(tag.equals(p.getString("ignore:"+name,"")))edit.remove("ignore:"+name);
        else{
            edit.putString("ignore:"+name,tag);
            if(tag.equals(p.getString("new:"+name,"")))edit.remove("new:"+name);
        }
        edit.apply();library();
    }
    static int saveBatch(SharedPreferences p,List<JSONObject> jobs,boolean wifi){
        int first=p.getInt("seq",100)+1,id=first;
        SharedPreferences.Editor edit=p.edit();
        Set<String> seen=new HashSet<>();
        for(JSONObject job:jobs){
            String url=job.optString("url"),repo=job.optString("repo");
            if(!seen.add(url)||queued(p,url)||job.optString("tag").equals(p.getString("ignore:"+repo,"")))continue;
            edit.putString("job"+id,job.toString()).putBoolean("wifi"+id,wifi);id++;
        }
        if(id==first)return 0;
        return edit.putInt("seq",id-1).commit()?id-first:-1;
    }
    static boolean queued(SharedPreferences p,String url){
        for(String key:p.getAll().keySet())if(key.matches("job[0-9]+")){
            try{if(url.equals(new JSONObject(p.getString(key,"{}")).optString("url")))return true;}
            catch(JSONException ignored){}
        }
        return false;
    }
    void batch(List<String[]> installed){
        List<JSONObject> jobs=new ArrayList<>();
        List<String> labels=new ArrayList<>();
        List<Boolean> defaults=new ArrayList<>();
        int skipped=0;
        for(String[] a:installed){
            if(!hasUpdate(a))continue;
            String repo=a[1];
            try{
                JSONObject job=new JSONObject(p.getString("candidate:"+repo,"{}"));
                String url=job.getString("url"),tag=job.getString("tag"),digest=job.getString("digest");
                if(p.getBoolean("failed:"+repo,false)||!tag.equals(p.getString("available:"+repo,""))||
                    !url.startsWith(WEB+repo+"/releases/download/")||!GitHub.safe(HttpUrl.parse(url))||
                    !(digest.isEmpty()||digest.matches("[A-Fa-f0-9]{64}"))||queued(p,url)){skipped++;continue;}
                String reason=ApkRules.Assess(job.getString("name"),cpu());
                labels.add(a[0]+"  "+installedVersion(a)+" → "+tag+"\n"+job.getString("name")+"\n"+reason+
                    (digest.isEmpty()?" · 无发布摘要":" · SHA-256"));
                defaults.add(ApkRules.Matches(reason)&&!digest.isEmpty());jobs.add(job);
            }catch(JSONException unavailable){skipped++;}
        }
        if(jobs.isEmpty()){toast("没有可批量下载的附件，请查看已有任务或逐项核对版本");return;}
        boolean[] selected=new boolean[jobs.size()];
        for(int i=0;i<jobs.size();i++)selected[i]=defaults.get(i);
        new AlertDialog.Builder(this).setTitle("选择更新"+(skipped>0?" · 已跳过 "+skipped+" 项":""))
            .setMultiChoiceItems(labels.toArray(new String[0]),selected,(d,i,on)->selected[i]=on)
            .setNeutralButton("取消",null).setPositiveButton("核对下载",(d,b)->{
                List<JSONObject> chosen=new ArrayList<>();
                for(int i=0;i<selected.length;i++)if(selected[i])chosen.add(jobs.get(i));
                if(chosen.isEmpty()){toast("尚未选择更新");return;}
                load(()->{
                    for(JSONObject job:chosen)if(job.optLong("size")<=0){
                        try(Response response=GitHub.download(job.getString("url"),0,"")){
                            if(response.code()!=200||response.body().contentLength()<=0)throw new IOException("无法确认文件大小，请单独下载");
                            job.put("size",response.body().contentLength());
                        }
                    }
                    return chosen;
                },this::confirmBatch);
            }).show();
    }
    void confirmBatch(List<JSONObject> jobs){
        long total=0;StringBuilder files=new StringBuilder();
        for(JSONObject job:jobs){
            total+=job.optLong("size");
            files.append(job.optString("repo")).append(" · ").append(job.optString("tag")).append("\n");
        }
        CheckBox wifi=new CheckBox(this);wifi.setText(R.string.wifi_only);wifi.setChecked(p.getBoolean("wifi",true));
        new AlertDialog.Builder(this).setTitle("下载 "+jobs.size()+" 项更新")
            .setMessage(files+String.format(Locale.ROOT,"\n合计 %.1f MB，下载后逐项确认安装。",total/1000000.0))
            .setView(wifi).setNegativeButton("取消",null).setPositiveButton("加入队列",(d,b)->{
                int first=p.getInt("seq",100)+1;
                int count=saveBatch(p,jobs,wifi.isChecked());
                if(count<=0){toast(count==0?"没有新增任务":"无法保存任务");return;}
                int id=first+count;
                for(int n=first;n<id;n++)schedule(n);
                home(2);
            }).show();
    }
    void library(){
        clear();title("应用库");
        List<String[]> installed=PhoneCatalog.select("全部","","");
        installed.removeIf(a->installedVersion(a).isEmpty());
        installed.sort(Comparator.comparing((String[] a)->!hasUpdate(a)));
        long updates=installed.stream().filter(this::hasUpdate).count();
        long last=p.getLong("lastLibrary",0);
        text(body,updates+" 个可更新  ·  识别到 "+installed.size()+" 款精选应用",16,FG);
        note(body,last==0?"尚未检查已安装应用":"上次检查 "+age(java.time.Instant.ofEpochMilli(last).toString())+
            (p.getInt("libraryErrors",0)>0?" · "+p.getInt("libraryErrors",0)+" 款未能刷新":""));
        button(body,checking?"正在检查…":"检查更新",true,this::checkLibrary).setEnabled(!checking);
        LinearLayout filters=box(body,true);
        String[] labels={"已安装","可更新","收藏","订阅","已忽略"};
        for(int i=0;i<labels.length;i++){
            int index=i;link(filters,labels[i],i==libraryTab,()->{libraryTab=index;library();});
        }
        rule(body,0);
        if(libraryTab<2||libraryTab==4){
            if(updates>0&&libraryTab!=4)button(body,"批量更新",false,()->batch(installed)).setEnabled(!checking);
            if(libraryTab==4&&installed.stream().noneMatch(a->p.contains("ignore:"+a[1])))note(body,"暂无忽略的版本");
            if(libraryTab==1&&updates==0)note(body,last==0?"请先检查更新":"暂无已确认的更新");
            for(String[] a:installed){
                String name=a[1],version=installedVersion(a),tag=p.getString("available:"+name,"");
                int cmp=PhoneCatalog.compareVersion(version,tag);
                String ignored=p.getString("ignore:"+name,"");
                boolean hidden=!ignored.isEmpty()&&ignored.equals(tag);
                if(libraryTab==4){
                    if(!ignored.isEmpty())button(body,a[0]+" · "+ignored+"  恢复提醒",false,()->toggleIgnore(name,ignored));
                    continue;
                }
                if(libraryTab==1&&!hasUpdate(a))continue;
                LinearLayout row=box(body,true);row.setPadding(0,dp(12),0,dp(12));
                appIcon(row,name,42);LinearLayout info=box(row,false);fill(info);
                info.setPadding(dp(10),0,dp(4),0);text(info,a[0],16,FG).setTypeface(Typeface.DEFAULT_BOLD);
                note(info,version+(tag.isEmpty()?"":cmp==1?" → "+tag:cmp==0?" · 已是最新版":cmp==-1?" · 高于正式版 "+tag:" · 请核对 "+tag));
                if(p.getBoolean("failed:"+name,false))note(info,tag.isEmpty()?"检查失败，请重试":"刷新失败 · 上次结果");
                else if(tag.isEmpty())note(info,p.contains("available:"+name)?"未找到匹配架构的 APK":"待检查");
                row.setOnClickListener(v->repo(name,"概览"));
                TextView action=button(row,cmp==1&&!hidden?"更新":"版本",cmp==1&&!hidden,()->repo(name,"发布"));
                action.setLayoutParams(new LinearLayout.LayoutParams(dp(64),-2));
                if(cmp==1){
                    LinearLayout controls=box(body,true);
                    link(controls,hidden?"已忽略 · 恢复提醒":"忽略此版本",false,()->toggleIgnore(name,tag));
                }
                rule(body,0);
            }
            note(body,"仅识别精选目录中有包名的应用。检查 GitHub 正式版，安装前由你确认。");
            return;
        }
        boolean subscriptions=libraryTab==3;
        if(subscriptions){
            note(body,"约每 6 小时检查正式版，仅提醒。");
            note(body,p.getString("watchResult",""));
        }
        String prefix=subscriptions?"watch:":"star:";
        TreeSet<String> names=new TreeSet<>();
        for(String key:p.getAll().keySet())if(key.startsWith(prefix))names.add(key.substring(prefix.length()));
        if(names.isEmpty())note(body,subscriptions?"在软件概览中订阅更新":"在软件概览中收藏感兴趣的项目");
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
        LinearLayout prefs=card();
        CheckBox personal=new CheckBox(this);personal.setText("个性化推荐");
        personal.setChecked(p.getBoolean("personal",true));prefs.addView(personal);
        personal.setOnCheckedChangeListener((v,on)->p.edit().putBoolean("personal",on).apply());
        note(prefs,"仅使用本机 Hub 已完成下载、收藏和订阅。关闭后按日轮换推荐。");
        note(prefs,"每日同步精选和榜单 · "+directory.size()+" 款 · 新上架 "+filtered("新上架","","").size()+" 款");
        note(prefs,"数据日期 "+asOf+" · "+(syncStamp==0?"使用内置目录":"同步于 "+age(java.time.Instant.ofEpochMilli(syncStamp).toString())));
        if(p.contains("catalogError"))note(prefs,p.getString("catalogError",""));
        button(prefs,syncing?"同步中…":"立即同步目录",false,()->syncFeed(true)).setEnabled(!syncing);
        LinearLayout c=card();text(c,"下载与通知",18,FG);
        CheckBox wifi=new CheckBox(this);wifi.setText("新任务默认仅使用非计费网络");wifi.setChecked(p.getBoolean("wifi",true));
        wifi.setOnCheckedChangeListener((v,b)->p.edit().putBoolean("wifi",b).apply());c.addView(wifi);
        button(c,"管理系统通知",false,this::notifications);
        button(c,"清空本次浏览缓存",false,()->{cache.clear();toast("已清空");});
        LinearLayout info=card();text(info,"GitHub Hub   /   0.13.6",18,RED);
        note(info,"Android "+Build.VERSION.RELEASE+" · "+Build.SUPPORTED_ABIS[0]+"\n公开仓库模式，不收集 Token。收藏、订阅和下载文件仅保存在本机。卸载会清除这些数据。");
        button(info,"项目主页",false,()->open(WEB+"George01230123/github-hub"));
    }
}


