package io.github.george01230123.githubhub;

import java.io.*;
import java.util.*;
import java.util.concurrent.TimeUnit;
import java.net.URLEncoder;
import okhttp3.*;

final class GitHub {
    static final OkHttpClient client = new OkHttpClient.Builder().connectTimeout(15,TimeUnit.SECONDS)
        .readTimeout(35,TimeUnit.SECONDS).followRedirects(false).build();
    private static final java.util.concurrent.atomic.AtomicLongArray limits=new java.util.concurrent.atomic.AtomicLongArray(2);
    static String enc(String s) throws Exception { return URLEncoder.encode(s,"UTF-8").replace("+","%20"); }
    static boolean repo(String s) { return s.matches("[A-Za-z0-9-]+/[A-Za-z0-9_.-]+") && !s.endsWith("/.") && !s.endsWith("/.."); }
    static String get(String path) throws Exception {
        int bucket=path.startsWith("search/")?1:0;
        long waitUntil=limits.get(bucket);
        if (System.currentTimeMillis()<waitUntil) throw new IOException("GitHub 限流，请在 "+new Date(waitUntil)+" 后重试");
        Request req = new Request.Builder().url("https://api.github.com/"+path)
            .header("User-Agent","GitHubHub-Android/0.13.5").header("Accept","application/vnd.github+json").build();
        try(Response r=client.newCall(req).execute()){
            if (r.code()==429 || r.code()==403 && ("0".equals(r.header("X-RateLimit-Remaining")) || r.header("Retry-After")!=null)) {
                long time=System.currentTimeMillis()+60000;
                try {
                    if (r.header("Retry-After")!=null) time=System.currentTimeMillis()+1000L*Long.parseLong(r.header("Retry-After"));
                    else time=Long.parseLong(r.header("X-RateLimit-Reset"))*1000L;
                } catch(NumberFormatException ignored){}
                limits.set(bucket,time);
                throw new IOException("GitHub 限流，请在 "+new Date(time)+" 后重试");
            }
            if (!r.isSuccessful()) throw new IOException("GitHub 返回 "+r.code()+(r.code()==404?"，未找到内容或无权访问":"，请稍后重试"));
            return r.body().source().request(4194305) ? tooLarge() : r.body().string();
        }
    }
    static String latestTag(String name)throws Exception{
        try{return new org.json.JSONObject(get("repos/"+name+"/releases/latest")).getString("tag_name");}
        catch(IOException e){
            if(!String.valueOf(e.getMessage()).startsWith("GitHub 限流"))throw e;
            return WebRelease.latest(name).getString("tag_name");
        }
    }
    static String tooLarge() throws IOException { throw new IOException("内容超过 4 MB，请在浏览器中查看"); }
    static boolean safe(HttpUrl u) {
        if(u==null || !u.isHttps() || u.port()!=443 || !u.username().isEmpty() || !u.password().isEmpty()) return false;
        return u.host().equals("github.com") || u.host().endsWith(".githubusercontent.com");
    }
    static Response asset(String repo,long id,String url,long offset,String etag)throws Exception{
        if(id<=0 || !repo(repo) || !url.startsWith("https://github.com/"+repo+"/releases/download/"))
            return download(url,offset,etag);
        Request.Builder request=new Request.Builder()
            .url("https://api.github.com/repos/"+repo+"/releases/assets/"+id)
            .header("Accept","application/octet-stream").header("Accept-Encoding","identity")
            .header("User-Agent","GitHubHub-Android/0.13.5");
        if(offset>0)request.header("Range","bytes="+offset+"-").header("If-Range",etag);
        if(System.currentTimeMillis()>=limits.get(0)){
            Response r;
            try{ r=client.newCall(request.build()).execute(); }
            catch(IOException e){return download(url,offset,etag);}
            if(r.isSuccessful())return r;
            try(r){
                if(r.isRedirect()){
                    String next=r.header("Location");
                    HttpUrl u=next==null?null:r.request().url().resolve(next);
                    if(!safe(u))throw new IOException("已拦截非 GitHub 附件重定向");
                    return download(u.toString(),offset,etag);
                }
                if(r.code()==403 || r.code()==429)limits.set(0,System.currentTimeMillis()+60000L);
            }
        }
        return download(url,offset,etag);
    }
    static Response download(String url,long offset,String etag) throws Exception {
        HttpUrl u=HttpUrl.parse(url);
        for(int i=0;i<8;i++){
            if(!safe(u)) throw new IOException("已拦截非 GitHub 下载地址");
            Request.Builder b=new Request.Builder().url(u).header("Accept-Encoding","identity").header("User-Agent","GitHubHub-Android/0.13.5");
            if(offset>0) b.header("Range","bytes="+offset+"-").header("If-Range",etag);
            Response r=client.newCall(b.build()).execute();
            if(!r.isRedirect()) return r;
            try(r){String next=r.header("Location"); u=next==null?null:u.resolve(next);}
        }
        throw new IOException("重定向过多");
    }
}
