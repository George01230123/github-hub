package io.github.george01230123.githubhub;

import android.content.*;
import java.util.*;
import java.io.*;
import java.nio.file.*;
import java.time.*;
import okhttp3.*;
import org.json.*;

final class DailyCatalog {
    static final String URL="https://raw.githubusercontent.com/George01230123/github-hub/catalog-data/catalog.json";
    static final long HOUR=3600000L;
    static final Set<String> built=new HashSet<>();
    static {
        for(String[] a:PhoneCatalog.select("全部","",""))built.add(a[1]);
    }
    static boolean due(long now,long last,long attempt){
        return (last<=0||last>now||now-last>=24*HOUR)&&(attempt<=0||attempt>now||now-attempt>=HOUR);
    }
    static boolean due(SharedPreferences p){
        return due(System.currentTimeMillis(),p.getLong("catalogSync",0),p.getLong("catalogAttempt",0));
    }
    static JSONObject parse(String source,String minimum)throws Exception{
        JSONObject feed=new JSONObject(source),rows=feed.getJSONObject("rows");
        String date=feed.getString("date");
        LocalDate.parse(date);
        if(feed.getInt("schema")!=1||date.compareTo(minimum)<0||rows.length()<100||rows.length()>300)
            throw new IOException("目录版本或数量异常");
        Set<String> ids=new HashSet<>(),repos=new HashSet<>();
        for(Iterator<String> it=rows.keys();it.hasNext();){
            String repo=it.next();JSONObject data=rows.getJSONObject(repo);JSONArray app=data.getJSONArray("app");
            String id=app.getString(4);
            if(!GitHub.repo(repo)||PhoneCatalog.byAuthor(repo)||!repos.add(repo.toLowerCase(Locale.ROOT))||
                !repo.equals(app.getString(1))||app.length()!=5||!ids.add(id)||!id.matches("[A-Za-z0-9_]+([.][A-Za-z0-9_]+)+")||
                !Arrays.asList(PhoneCatalog.GROUPS).contains(app.getString(2))||app.getString(2).equals("本作者项目")||
                app.getString(0).isEmpty()||app.getString(0).length()>128||app.getString(3).length()>400||
                data.getLong("stars")<0||data.getLong("downloads")<0)throw new IOException("目录条目异常");
            if(!built.contains(repo)){
                for(String type:new String[]{"icon","shot"}){
                    JSONObject file=data.getJSONObject(type);
                    String path=file.getString("name");
                    if(!path.startsWith("/"+id+"/")||!path.matches("/[a-zA-Z0-9/_=.+-]+")||path.contains("..")
                        ||!file.getString("sha256").matches("[a-f0-9]{64}")||file.getLong("size")<=0||file.getLong("size")>2500000)
                        throw new IOException("图像来源异常");
                }
            }
        }
        return feed;
    }
    static synchronized boolean sync(Context context,boolean force)throws Exception{
        SharedPreferences p=HubJobs.prefs(context);
        if(!force&&!due(p))return false;
        p.edit().putLong("catalogAttempt",System.currentTimeMillis()).apply();
        try{
            Request req=new Request.Builder().url(URL).header("Cache-Control","no-cache").build();
            try(Response response=GitHub.client.newCall(req).execute()){
                if(!response.isSuccessful()||response.body().source().request(1048577))throw new IOException("目录下载异常");
                String source=response.body().string();
                JSONObject feed=parse(source,p.getString("catalogDate","2027-01-02"));
                if(Thread.currentThread().isInterrupted())throw new InterruptedIOException();
                if(!p.edit().putString("catalogData",source).putString("catalogDate",feed.getString("date"))
                    .putLong("catalogSync",System.currentTimeMillis()).remove("catalogError").commit())throw new IOException("保存失败");
                return true;
            }
        }catch(Exception e){
            p.edit().putString("catalogError","上次同步失败，已保留原目录").apply();throw e;
        }
    }
    static File picture(Context c,JSONObject info)throws Exception{
        String sha=info.getString("sha256");
        File target=new File(c.getCacheDir(),"fd-"+sha);
        if(target.exists()&&Transfer.hash(target).equals(sha))return target;
        String path=info.getString("name");
        for(String host:new String[]{"https://f-droid.org/repo","https://ftp.fau.de/fdroid/repo"}){
            try(Response response=GitHub.client.newCall(new Request.Builder().url(host+path).build()).execute()){
                long length=info.getLong("size");
                if(!response.isSuccessful()||response.body().source().request(length+1))continue;
                byte[] bytes=response.body().bytes();
                if(bytes.length!=length)continue;
                File tmp=File.createTempFile("fd-",".part",c.getCacheDir());
                try{
                    Files.write(tmp.toPath(),bytes);
                    if(!Transfer.hash(tmp).equalsIgnoreCase(sha))continue;
                    Files.move(tmp.toPath(),target.toPath(),StandardCopyOption.REPLACE_EXISTING);
                    return target;
                }finally{tmp.delete();}
            }catch(IOException ignored){}
        }
        throw new IOException("图片暂时不可用");
    }
    static int relevance(String[] app,Map<String,Integer> interests,Set<String> seen,JSONObject data,long day){
        if(seen.contains(app[1]))return -1;
        int affinity=interests.getOrDefault(app[2],0);
        int stars=data==null?0:data.optInt("stars");
        int fresh=data!=null&&data.has("added")?12:0;
        int rotation=Math.floorMod((app[1]+"/"+day).hashCode()^(int)(day*7919),17);
        return Math.min(affinity,8)*40+fresh+rotation+(int)Math.log1p(Math.max(0,stars));
    }
}
