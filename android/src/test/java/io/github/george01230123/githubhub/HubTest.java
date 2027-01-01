package io.github.george01230123.githubhub;

import org.junit.*;
import org.junit.rules.TemporaryFolder;
import static org.junit.Assert.*;
import java.util.*;
import java.io.*;
import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import org.json.*;
import okhttp3.*;

public class HubTest {
    @Test public void actualLocalSendArmNames(){
        assertTrue(ApkRules.Matches(ApkRules.Assess("LocalSend-1.19.1-android-arm64v8.apk","Arm64")));
        assertFalse(ApkRules.Matches(ApkRules.Assess("LocalSend-1.19.1-android-arm32v7.apk","Arm64")));
    }
    @Test public void curatedAppsHaveUniqueValidRepositories(){
        Set<String> names=new HashSet<>();
        for(String[] app:PhoneCatalog.select("全部","","")){
            assertEquals(5,app.length);assertTrue(GitHub.repo(app[1]));assertTrue(names.add(app[1]));
        }
        assertEquals(16,names.size());
    }
    @Test public void localSearchAndPinRespectCategory(){
        assertEquals("GitHub Hub",PhoneCatalog.select("全部","","George01230123/github-hub").get(0)[0]);
        assertEquals(1,PhoneCatalog.select("效率","文件互传","").size());
        assertTrue(PhoneCatalog.select("影音","Markor","").isEmpty());
    }
    @Rule public TemporaryFolder folder=new TemporaryFolder();
    File file;
    static final String HASH="bef57ec7f53a6d40beb640a780a639c83bc29ac8a9816f1fc6c5c6dcd93c4721";
    @Before public void init(){file=new File(folder.getRoot(),"x.apk");}
    void prefix(String tag)throws Exception{
        Files.write(Path.of(file+".part"),"abc".getBytes());
        try(DataOutputStream t=new DataOutputStream(new FileOutputStream(file+".etag"))){t.writeUTF(tag);}
    }
    Response response(int code,String content,String tag,String range){
        return new Response.Builder().code(code).request(new Request.Builder().url("https://github.com").build())
            .protocol(Protocol.HTTP_1_1).message("fixture").header("ETag",tag).header("Content-Range",range)
            .body(ResponseBody.create(content,MediaType.get("application/octet-stream"))).build();
    }
    String transfer(Transfer.Source s)throws Exception{return Transfer.run(file,6,HASH,s,n->{});}
    @Test public void resumeAfterRestart()throws Exception{
        prefix("\"v1\"");
        assertEquals(HASH,transfer((n,t)->{
            assertEquals(3,n);assertEquals("\"v1\"",t);return response(206,"def",t,"bytes 3-5/6");
        }));
        assertEquals("abcdef",new String(Files.readAllBytes(file.toPath())));
        assertEquals(HASH,transfer((n,t)->{throw new AssertionError("completed file must not re-download");}));
    }
    @Test public void changedTagRejected()throws Exception{
        prefix("\"v1\"");
        assertThrows(Transfer.Invalid.class,()->transfer((n,t)->response(206,"def","\"v2\"","bytes 3-5/6")));
        assertFalse(file.exists());assertEquals("abc",new String(Files.readAllBytes(Path.of(file+".part"))));
    }
    @Test public void wrongRangeRejected()throws Exception{
        prefix("\"v1\"");
        assertThrows(Transfer.Invalid.class,()->transfer((n,t)->response(206,"def",t,"bytes 2-4/6")));
        assertFalse(file.exists());
    }
    @Test public void weakValidatorForcesFullRequest()throws Exception{
        prefix("W/\"v1\"");
        transfer((n,t)->{assertEquals(0,n);return response(200,"abcdef","","");});
    }
    @Test public void fullResponseNeverAppended()throws Exception{
        prefix("\"v1\"");
        transfer((n,t)->response(200,"abcdef","\"v2\"",""));
        assertEquals(6,file.length());
    }
    @Test public void rangeNotSatisfiableRestartsOnce()throws Exception{
        prefix("\"v1\"");
        List<Long> calls=new ArrayList<>();
        transfer((n,t)->{calls.add(n);return n==0?response(200,"abcdef","",""):response(416,"","","");});
        assertEquals(List.of(3L,0L),calls);
    }
    @Test public void interruptedWriteResumesExactBytes()throws Exception{
        byte[] source=new byte[220000];new Random(27).nextBytes(source);
        Transfer.Source send=(n,t)->{
            if(n!=0)assertEquals("\"stable\"",t);
            Response r=response(n==0?200:206,"","\"stable\"","bytes "+n+"-219999/220000");
            return r.newBuilder().body(ResponseBody.create(Arrays.copyOfRange(source,(int)n,source.length),
                MediaType.get("application/octet-stream"))).build();
        };
        assertThrows(InterruptedIOException.class,()->Transfer.run(file,source.length,"",send,n->{throw new InterruptedIOException();}));
        long saved=new File(file+".part").length();assertTrue(saved>0&&saved<source.length);
        Transfer.run(file,source.length,"",(n,t)->{assertEquals(saved,n);return send.open(n,t);},n->{});
        assertArrayEquals(source,Files.readAllBytes(file.toPath()));
    }
    @Test public void digestMismatchNeverCommitted(){
        assertThrows(Transfer.Invalid.class,()->transfer((n,t)->response(200,"abcdew","","")));
        assertFalse(file.exists());
    }
    @Test public void lengthMismatchRejected(){
        assertThrows(Transfer.Invalid.class,()->transfer((n,t)->response(200,"abc","","")));
        assertFalse(file.exists());
    }
    @Test public void invalidSourceBlocked(){
        for(String url:List.of("http://github.com/a","https://github.com.evil.example/a","https://github.com:82/a","https://user@github.com/a"))
            assertFalse(GitHub.safe(HttpUrl.parse(url)));
        assertTrue(GitHub.safe(HttpUrl.parse("https://release-assets.githubusercontent.com/file")));
        assertFalse(GitHub.repo("x/.."));assertTrue(GitHub.repo("a/b"));
    }
    @Test public void sharedRules(){
        for(String name:List.of("QiduReader-Full-0.4.2.apk","QiduReader-Lite-0.3.6.apk"))
            assertEquals("未标明架构",ApkRules.Assess(name,"Arm64"));
        assertTrue(ApkRules.Matches(ApkRules.Assess("a-x86_64.apk","X64")));
        assertTrue(ApkRules.Matches(ApkRules.Assess("a-arm64-v8a.apk","Arm64")));
        assertTrue(ApkRules.Matches(ApkRules.Assess("a-armeabi-v7a.apk","Arm")));
        for(String name:List.of("a-x64-arm64.apk","arm64-win.apk","app-debug-universal.apk","x86.apk"))
            assertFalse(ApkRules.Matches(ApkRules.Assess(name,"Arm64")));
        String reason=ApkRules.Assess("a-universal.apk","Arm64");
        assertTrue(ApkRules.Eligible(false,false,true,reason));
        assertFalse(ApkRules.Eligible(false,true,true,reason));
        assertFalse(ApkRules.Eligible(true,false,true,reason));
        assertFalse(ApkRules.Eligible(false,false,false,reason));
    }
    @Test public void websiteRestrictsRepoAndTag()throws Exception{
        String html="<li><a href='/a/b/releases/download/v1/test.apk'>app</a><span>sha256:"+HASH+"</span></li>"
            +"<li><a href='/evil/b/releases/download/v1/test.apk'>fake</a></li>";
        JSONArray a=WebRelease.parse("a/b","v1",html).getJSONArray("assets");
        assertEquals(1,a.length());assertEquals("sha256:"+HASH,a.getJSONObject(0).getString("digest"));
        assertThrows(IOException.class,()->WebRelease.parse("a/b","v2",html));
    }
    @Test public void treeRejectsTraversal()throws Exception{
        assertThrows(IOException.class,()->PublicTree.encode("dir/../x"));
        assertEquals("dir/a%20b",PublicTree.encode("dir/a b"));
        assertThrows(IOException.class,()->PublicTree.parse("<html></html>"));
    }
}

