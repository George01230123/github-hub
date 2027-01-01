package io.github.george01230123.githubhub;

import java.util.*;

final class PhoneCatalog {
    static final String[] APPS={
        "LocalSend|localsend/localsend|效率|局域网文件互传|org.localsend.localsend_app",
        "栖读|George01230123/QiduReader-Android|阅读|本地小说阅读与书架|-",
        "GitHub Hub|George01230123/github-hub|工具|开源软件商店与更新|io.github.george01230123.githubhub",
        "NewPipe|TeamNewPipe/NewPipe|影音|视频订阅与播放|org.schabi.newpipe",
        "Fossify Gallery|FossifyOrg/Gallery|影音|相册与照片管理|org.fossify.gallery",
        "Etar|Etar-Group/Etar-Calendar|效率|日程与提醒|ws.xsoh.etar",
        "AntennaPod|AntennaPod/AntennaPod|影音|播客订阅与离线收听|de.danoeh.antennapod",
        "Markor|gsantner/markor|阅读|Markdown 笔记|net.gsantner.markor",
        "Fossify Files|FossifyOrg/File-Manager|工具|本地文件整理|org.fossify.filemanager",
        "Fossify Calendar|FossifyOrg/Calendar|效率|本地日历|org.fossify.calendar",
        "Librera Reader|foobnix/LibreraReader|阅读|多格式电子书|com.foobnix.pdf.reader",
        "Feeder|spacecowboy/Feeder|阅读|RSS 聚合阅读|com.nononsenseapps.feeder",
        "Organic Maps|organicmaps/organicmaps|工具|离线地图与导航|app.organicmaps",
        "Termux|termux/termux-app|工具|移动终端|com.termux",
        "Tasks.org|tasks/tasks|效率|待办事项与清单|org.tasks",
        "Auxio|OxygenCobalt/Auxio|影音|本地音乐播放|org.oxycblt.auxio",
    };
    static List<String[]> select(String filter,String keyword,String pin){
        List<String[]> results=new ArrayList<>();
        String q=keyword.trim().toLowerCase(Locale.ROOT);
        for(String row:APPS){
            String[] entry=row.split("\\|");
            if(!filter.equals("全部")&&!filter.equals(entry[2]))continue;
            if(!row.toLowerCase(Locale.ROOT).contains(q))continue;
            if(pin.equals(entry[1]))results.add(0,entry);else results.add(entry);
        }
        return results;
    }
}
