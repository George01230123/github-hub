package io.github.george01230123.githubhub;

import android.app.*;
import android.app.job.*;
import android.content.*;
import android.os.*;
import java.util.*;
import java.util.concurrent.*;
import java.io.*;
import org.json.*;

public final class HubJobs extends JobService {
    static final int WATCH=1,CATALOG=2;
    static final ExecutorService workers=Executors.newFixedThreadPool(3);
    static final Map<Integer,Future<?>> running=new ConcurrentHashMap<>();
    static final Set<Integer> busy=ConcurrentHashMap.newKeySet();
    static SharedPreferences prefs(Context c){return c.getSharedPreferences("hub",MODE_PRIVATE);}
    static File file(Context c,int id){return new File(c.getFilesDir(),id+".apk");}
    static JobScheduler scheduler(Context c){return c.getSystemService(JobScheduler.class);}
    static void schedule(Context c,int id){
        SharedPreferences p=prefs(c);
        JobInfo.Builder b=new JobInfo.Builder(id,new ComponentName(c,HubJobs.class))
            .setPersisted(true).setRequiredNetworkType(id!=WATCH && id!=CATALOG && p.getBoolean("wifi"+id,true)
                ?JobInfo.NETWORK_TYPE_UNMETERED:JobInfo.NETWORK_TYPE_ANY);
        if(id==CATALOG)b.setPeriodic(24*3600000L);
        else if(id==WATCH) b.setPeriodic(6*3600000L);
        else b.setBackoffCriteria(30000,JobInfo.BACKOFF_POLICY_EXPONENTIAL);
        if(scheduler(c).schedule(b.build())!=JobScheduler.RESULT_SUCCESS) throw new IllegalStateException("系统未接受后台任务");
    }
    static void stop(Context c,int id){
        scheduler(c).cancel(id);
        synchronized (busy) {
            Future<?> f=running.remove(id);
            if(f!=null) f.cancel(true);
        }
    }
    static void notify(Context c,int id,String title,String body){
        NotificationManager m=c.getSystemService(NotificationManager.class);
        m.createNotificationChannel(new NotificationChannel("events","更新与下载",NotificationManager.IMPORTANCE_DEFAULT));
        if(!m.areNotificationsEnabled()) return;
        Intent intent=new Intent(c,MainActivity.class).putExtra("tab",id==WATCH?1:2);
        PendingIntent open=PendingIntent.getActivity(c,id,intent,PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        m.notify(id,new Notification.Builder(c,"events").setSmallIcon(R.drawable.hub).setContentTitle(title)
            .setContentText(body).setContentIntent(open).setAutoCancel(true).build());
    }
    static String check(Context c) throws Exception {
        SharedPreferences p=prefs(c);
        int checked=0,updates=0,failed=0;
        for(String key:p.getAll().keySet()){
            if(!key.startsWith("watch:")) continue;
            String repo=key.substring(6);
            String latest;
            try{latest=GitHub.latestTag(repo);}catch(Exception unavailable){failed++;continue;}
            if(!p.contains(key)) continue;
            String old=p.getString(key,"");
            if(latest.equals(p.getString("ignore:"+repo,""))){
                    p.edit().remove("new:"+repo).apply();checked++;continue;
                }
                if(old.isEmpty()) p.edit().putString(key,latest).apply();
            else if(!old.equals(latest)){
                if(!latest.equals(p.getString("new:"+repo,""))) notify(c,WATCH,"发现新正式版",repo+" · "+latest);
                p.edit().putString("new:"+repo,latest).apply();
                updates++;
            } else p.edit().remove("new:"+repo).apply();
            checked++;
        }
        return "已检查 "+checked+" 个订阅 · "+updates+" 个版本变化 · "+failed+" 个无法读取";
    }
    @Override public boolean onStartJob(JobParameters params){
        int id=params.getJobId();
        if(busy.contains(id)){
            new Handler(Looper.getMainLooper()).post(()->jobFinished(params,true));
            return true;
        }
        FutureTask<Void> task=new FutureTask<>(()->{
            synchronized (busy) {
                if(Thread.currentThread().isInterrupted() || !running.containsKey(id) || !busy.add(id))return null;
            }
            boolean retry=false;
            SharedPreferences p=prefs(this);
            try {
                if(id==CATALOG)DailyCatalog.sync(this,true);
                else if(id==WATCH) p.edit().putString("watchResult",check(this)).apply();
                else {
                    JSONObject a=new JSONObject(p.getString("job"+id,""));
                    String name=a.getString("name"),url=a.getString("url");
                    p.edit().putString("state"+id,"正在连接").apply();
                    String sha=Transfer.run(file(this,id),a.getLong("size"),a.getString("digest"),
                        (off,tag)->GitHub.asset(a.getString("repo"),a.optLong("assetId"),url,off,tag),n->{
                            if(!running.containsKey(id))throw new InterruptedIOException();
                            p.edit().putString("state"+id,"下载中 · "+(n*100/a.getLong("size"))+"%").apply();
                        });
                    p.edit().putString("hash"+id,sha).putString("state"+id,"已完成").apply();
                    notify(this,id,"下载完成，等待审阅",name);
                }
            } catch(Exception e){
                if(id==CATALOG)retry=e instanceof IOException;
                else if(id==WATCH) p.edit().putString("watchResult","检查失败 · "+e.getMessage()).apply();
                else if(running.containsKey(id)){
                    int tries=p.getInt("tries"+id,0)+1;
                    retry=e instanceof IOException && !(e instanceof Transfer.Invalid) && tries<4;
                    p.edit().putInt("tries"+id,tries).putString("state"+id,(retry?"等待重试 · ":"失败 · ")+e.getMessage()).apply();
                }
            } finally {
                synchronized (busy) {
                    if(running.remove(id)!=null) jobFinished(params,retry);
                    busy.remove(id);
                }
            }
            return null;
        });
        running.put(id,task);
        workers.execute(task);
        return true;
    }
    @Override public boolean onStopJob(JobParameters params){
        int id=params.getJobId();
        synchronized (busy) {
            Future<?> f=running.remove(id);
            if(f!=null) f.cancel(true);
        }
        if(id!=WATCH && prefs(this).contains("job"+id) && !"已暂停".equals(prefs(this).getString("state"+id,"")))
            prefs(this).edit().putString("state"+id,"等待网络或系统调度").apply();
        return true;
    }
}
