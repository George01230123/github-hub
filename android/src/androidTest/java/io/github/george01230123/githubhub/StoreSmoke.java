package io.github.george01230123.githubhub;

import android.app.*;
import android.content.*;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.util.concurrent.atomic.AtomicReference;

// Release instrumentation is a separate test APK. Never bundled with the store.
public final class StoreSmoke extends Instrumentation {
    @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }
    static TextView find(View v,String label){
        if(v instanceof TextView && ((TextView)v).getText().toString().equals(label))return (TextView)v;
        if(v instanceof ViewGroup){
            ViewGroup group=(ViewGroup)v;
            for(int i=0;i<group.getChildCount();i++){
                TextView found=find(group.getChildAt(i),label);
                if(found!=null)return found;
            }
        }
        return null;
    }
    static TextView require(View v,String label){
        TextView t=find(v,label);
        if(t==null)throw new AssertionError("Missing "+label);
        return t;
    }
    @Override public void onStart(){
        Bundle result=new Bundle();
        try{
            Intent i=new Intent(getTargetContext(),MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            MainActivity a=(MainActivity)startActivitySync(i);
            AtomicReference<Throwable> error=new AtomicReference<>();
            runOnMainSync(()->{
                try{
                    a.home(0);
                    require(a.body,"全部");
                    if(find(a.body,"栖读")!=null)throw new AssertionError("author leaked");
                    require(a.body,"本作者项目").performClick();require(a.body,"栖读 · Android");require(a.body,"CursorStudio");
                    require(a.body,"阅读").performClick();
                    require(a.body,"Markor");
                    require(a.body,"全部").performClick();
                    if(!a.localVersion(a.getPackageName()).endsWith("0.13.6")) throw new AssertionError("version");
                    a.query="文件互传";a.discover();require(a.body,"LocalSend");
                    a.query="";
                    require(a.body,"游戏").performClick();require(a.body,"Pixel Wheels");
                    require(a.body,"音频").performClick();require(a.body,"Auxio");
                    require(a.nav,"排行榜").performClick();require(a.body,"星标最多");
                    require(a.body,"下载最多").performClick();require(a.body,"NewPipe");
                    require(a.body,"最近发布").performClick();require(a.body,"地图").performClick();
                    require(a.body,"Organic Maps");
                    require(a.nav,"应用库").performClick();require(a.body,"检查更新");
                    require(a.body,"GitHub Hub");require(a.body,"可更新").performClick();
                    require(a.body,"收藏").performClick();require(a.body,"订阅").performClick();
                    require(a.body,"已忽略").performClick();require(a.body,"已安装").performClick();
                    require(a.nav,"下载").performClick();require(a.body,"下载管理");
                    require(a.nav,"设置").performClick();require(a.body,"GitHub Hub   /   0.13.6");
                    require(a.nav,"发现").performClick();require(a.body,"全部");
                    SharedPreferences original=a.p;
                    SharedPreferences test=a.getSharedPreferences("catalog-test",Context.MODE_PRIVATE);
                    try{
                        a.p=test;
                        test.edit().clear().putBoolean("star:gsantner/markor",true).apply();
                        a.home(0);require(a.body,"阅读推荐");
                        test.edit().putString("hash101","test").putString("job101","{\"repo\":\"TeamNewPipe/NewPipe\"}").apply();
                        a.home(0);require(a.body,"影音推荐");
                        test.edit().putBoolean("personal",false).apply();
                        a.home(0);require(a.body,"今日推荐");
                        result.putString("recommend","PASS favorite, completed download, opt out");
                    }finally{a.p=original;test.edit().clear().apply();a.home(0);}
                    if(a.syncStamp>0){
                        result.putInt("onlineCatalog",a.directory.size());
                        for(String[] entry:a.directory)if(PhoneCatalog.byAuthor(entry[1]))throw new AssertionError("author in online list");
                        result.putInt("recent",a.filtered("新上架","","").size());
                    }
                    result.putString("store","PASS ranking / filters / library tabs / category / local search / installed version / library / downloads / settings / home");
                }catch(Throwable e){error.set(e);}
            });
            if(error.get()!=null)throw error.get();
            SharedPreferences fixture=getTargetContext().getSharedPreferences("queue-test",Context.MODE_PRIVATE);
            if(!fixture.edit().clear().putString("ignore:third","v1").commit())throw new AssertionError("fixture storage");
            try{
                java.util.List<org.json.JSONObject> jobs=new java.util.ArrayList<>();
                for(String name:new String[]{"first","second","first","third"})
                    jobs.add(new org.json.JSONObject().put("repo",name).put("tag","v1").put("url","https://example.invalid/"+name));
                if(MainActivity.saveBatch(fixture,jobs,true)!=2||fixture.getInt("seq",0)!=102||
                    !fixture.getBoolean("wifi102",false)||MainActivity.saveBatch(fixture,jobs,true)!=0)
                    throw new AssertionError("batch duplicate or ignored");
                fixture.edit().remove("ignore:third").commit();
                if(MainActivity.saveBatch(fixture,jobs,false)!=1||fixture.getBoolean("wifi103",true))
                    throw new AssertionError("restore update");
                result.putString("batch","PASS two queued, duplicate and ignored skipped, restored in isolated preferences");
            }finally{fixture.edit().clear().commit();}
            int decoded=0;
            for(String[] app:PhoneCatalog.select("全部","","")){
                android.graphics.Bitmap image=a.readPicture(app[4]+".shot",240);
                if(image==null)throw new AssertionError(app[0]+" screenshot");
                image.recycle();decoded++;
                if(a.iconFor(app[1])==R.drawable.hub&&!app[4].equals(a.getPackageName())){
                    android.graphics.Bitmap icon=a.readPicture(app[4]+".icon",128);
                    if(icon==null)throw new AssertionError(app[0]+" icon");
                    icon.recycle();
                }
            }
            result.putInt("screenshots",decoded);
            result.putString("cpu",a.cpu());
            try {
                String tag=GitHub.latestTag("George01230123/github-hub");
                result.putString("network","GitHub latest "+tag);
            } catch(Exception e){result.putString("network","unavailable "+e.getClass().getSimpleName());}
            java.io.File sample=java.io.File.createTempFile("hubsmoke",".sha256",a.getCacheDir());
            if(!sample.delete())throw new java.io.IOException("Cannot prepare cache");
            try{
                String url="https://github.com/George01230123/github-hub/releases/download/v0.10.1/GitHubHub-0.10.1-win-x64.exe.sha256";
                String digest="aec03004724975e924631973021d1aacdd94a914472ad219231fb7a0a2ad9e62";
                String actual=Transfer.run(sample,95,digest,(offset,etag)->GitHub.asset("George01230123/github-hub",951192231L,url,offset,etag),bytes->{});
                if(!digest.equals(actual))throw new AssertionError("digest");
                result.putString("download","PASS 95 bytes SHA256 "+actual);
            }finally{
                sample.delete();
                new java.io.File(sample+".part").delete();
                new java.io.File(sample+".etag").delete();
            }
            // Optional check of our own QA sample, never inspect unrelated packages.
            android.content.SharedPreferences prefs=HubJobs.prefs(a);
            for(int job=prefs.getInt("seq",100);job>100;job--){
                if(!prefs.contains("job"+job))continue;
                org.json.JSONObject entry=new org.json.JSONObject(prefs.getString("job"+job,"{}"));
                if(!"George01230123/QiduReader-Android".equals(entry.optString("repo")) ||
                   !"QiduReader-Lite-0.3.6.apk".equals(entry.optString("name")))continue;
                java.io.File file=HubJobs.file(a,job);
                String actual=Transfer.verify(file,3545710,"3b6c32ea0c3bf7594b2b25d6e0818675fd96958f58c8e5db98690819f980efa8");
                if(!actual.equals(prefs.getString("hash"+job,"")))throw new AssertionError("saved hash");
                android.content.pm.PackageInfo info=a.getPackageManager().getPackageArchiveInfo(file.getPath(),android.content.pm.PackageManager.GET_SIGNATURES);
                if(info==null || info.signatures==null || info.signatures.length==0)throw new AssertionError("unsigned");
                result.putString("apk","PASS "+info.packageName+" "+info.versionName+" "+actual);
                break;
            }
            finish(Activity.RESULT_OK,result);
        }catch(Throwable e){
            result.putString("failure",e.toString());finish(Activity.RESULT_CANCELED,result);
        }
    }
}
