package io.github.george01230123.githubhub;

import java.io.*;
import java.util.*;
import org.jsoup.Jsoup;
import org.jsoup.nodes.Element;
import org.json.*;
import okhttp3.*;

// User-initiated read-only website view. Keep the entire walk at the root commit.
final class PublicTree {
    final String repo,commit;
    final JSONArray root;
    PublicTree(String name)throws Exception{
        repo=name;
        JSONObject data=parse(read("https://github.com/"+repo,4194304));
        commit=data.getJSONObject("refInfo").getString("currentOid");
        if(!commit.matches("[a-f0-9]{40}"))throw new IOException("无法核对提交号");
        root=data.getJSONObject("tree").getJSONArray("items");
    }
    static String read(String url,int limit)throws Exception{
        try(Response r=GitHub.download(url,0,"")){
            if(!r.isSuccessful())throw new IOException("网页返回 "+r.code());
            if(r.body().source().request(limit+1L))throw new IOException("超出预览大小");
            return r.body().string();
        }
    }
    static JSONObject parse(String html)throws Exception{
        for(Element el:Jsoup.parse(html).select("script[type=application/json]")){
            JSONObject p=new JSONObject(el.data()).optJSONObject("payload");
            if(p==null)continue;
            for(String key:new String[]{"codeViewRepoRoute","codeViewTreeRoute"})
                if(p.has(key))return p.getJSONObject(key);
        }
        throw new IOException("未识别目录，请在原页查看");
    }
    static String encode(String path)throws Exception{
        for(String part:path.split("/",-1)) if(part.isEmpty()||part.equals(".")||part.equals(".."))
            throw new IOException("无效路径");
        return GitHub.enc(path).replace("%2F","/");
    }
    JSONArray list(String path)throws Exception{
        if(path.isEmpty())return root;
        return parse(read("https://github.com/"+repo+"/tree/"+commit+"/"+encode(path),4194304))
            .getJSONObject("tree").getJSONArray("items");
    }
    String raw(String path)throws Exception{
        String s=read("https://raw.githubusercontent.com/"+repo+"/"+commit+"/"+encode(path),512000);
        if(s.indexOf(0)>=0)throw new IOException("二进制文件不支持预览");
        return s;
    }
    String readme()throws Exception{
        for(int i=0;i<root.length();i++){
            String name=root.getJSONObject(i).getString("name");
            if(name.toLowerCase(Locale.ROOT).matches("readme(\\.[a-z0-9]+)?"))return raw(name);
        }
        throw new IOException("未发现根目录 README");
    }
}
