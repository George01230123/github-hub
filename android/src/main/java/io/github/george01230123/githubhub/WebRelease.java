package io.github.george01230123.githubhub;

import java.io.*;
import java.util.*;
import java.util.regex.*;
import okhttp3.*;
import org.jsoup.Jsoup;
import org.jsoup.nodes.*;
import org.json.*;

// Optional public website view. Uses only public release links and never executes markup.
final class WebRelease {
    static JSONObject latest(String repo) throws Exception {
        String base="https://github.com/"+repo+"/releases/";
        String tag;
        try(Response r=GitHub.download(base+"latest",0,"")){
            String url=r.request().url().toString();
            if(!r.isSuccessful() || !url.startsWith(base+"tag/")) throw new IOException("未找到公开正式版");
            tag=url.substring((base+"tag/").length());
        }
        try(Response r=GitHub.download(base+"expanded_assets/"+tag,0,"")){
            if(!r.isSuccessful() || r.body().source().request(4000001))throw new IOException("无法获取公开资源列表");
            return parse(repo,tag,r.body().string());
        }
    }
    static JSONObject parse(String repo,String tag,String html)throws Exception{
        JSONArray assets=new JSONArray();
        String prefix="/"+repo+"/releases/download/"+tag+"/";
        for(Element li:Jsoup.parse(html).select("li")){
            Element link=li.selectFirst("a[href]");
            if(link==null || !link.attr("href").startsWith(prefix))continue;
            String name=link.attr("href").substring(prefix.length());
            Matcher m=Pattern.compile("sha256:[a-fA-F0-9]{64}").matcher(li.text());
            assets.put(new JSONObject().put("name",java.net.URLDecoder.decode(name.replace("+","%2B"),"UTF-8"))
                .put("browser_download_url","https://github.com"+link.attr("href")).put("digest",m.find()?m.group():""));
        }
        if(assets.length()==0)throw new IOException("未识别到公开附件，请打开原发布页核对");
        return new JSONObject().put("tag_name",tag).put("assets",assets);
    }
}
