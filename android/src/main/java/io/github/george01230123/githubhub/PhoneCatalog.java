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
        "DevSwitch|retransmit/DevSwitch|开发|快捷切换安卓开发者选项与无线调试|app.devswitch",
        "Knit|getknit/knit|社交|通过蓝牙或附近的无线网络与身边设备通信|app.getknit.knit",
        "XFiles|Local1stDotApp/XFiles|文件|在双栏间整理本地文件，浏览压缩包|app.local1st.files",
        "Marmalade STT|maxwhipw/marmalade-stt-android|效率|用离线语音识别为键盘输入文字|app.marmalade.stt",
        "Marmalade TTS|maxwhipw/marmalade-tts-android|工具|在设备上朗读文字，供其他应用调用|app.marmalade.tts",
        "Olauncher|tanujnotes/Olauncher|工具|用文字列表启动应用，每天更换壁纸|app.olauncher",
        "Omnitext|hikashop-nicolas/omnitext|效率|在手机上查看文档、表格和演示文稿|app.omnitext",
        "Pachli for Mastodon|pachli/pachli-android|社交|浏览 Mastodon 时间线，发布和回复消息|app.pachli",
        "PlugBrain|msbelaid/PlugBrain|效率|打开容易分心的应用前先做一道速算题|app.plugbrain.android",
        "Peristyle|Hamza417/Peristyle|工具|从多个图片目录轮换桌面壁纸|app.simple.peri",
        "Tally|IamAndelib/Tally-android|生活|离线记录支出，区分账户和币种|app.tally.expenses",
        "Wispar|Scriptbash/Wispar|阅读|关注学术期刊，追踪新论文|app.wispar.wispar",
        "OpenDocument Reader|opendocument-app/OpenDocument.droid|阅读|打开 LibreOffice 文档、表格和演示文稿|at.tomtasche.reader",
        "Healthy Battery Charging|vbresan/HealthyBatteryCharging|工具|设置电量提醒，按自己的习惯安排充电|biz.binarysolutions.healthybatterycharging",
        "Road Trip Radar|digiexchris/RoadTripRadar|地图|在公路旅行地图上查看周边天气|ca.voiditswarranty.roadtripradar",
        "Fogwave|kalarina-bit/Fogwave|音频|在线收听立陶宛广播电台|cc.skysparkle.fogwave",
        "Matewave|kalarina-bit/Matewave|游戏|离线练习国际象棋开局，与电脑或朋友对弈|cc.skysparkle.matewave",
        "Rhythm|cromaguy/Rhythm|音频|整理本地曲库，按专辑和歌手播放音乐|chromahub.rhythm.app",
        "Tarnhelm|lz233/Tarnhelm|工具|分享前移除网址中多余的跟踪参数|cn.ac.lz233.tarnhelm",
        "VerveDo|Super12138/VerveDo|效率|用待办清单安排任务，记录完成情况|cn.super12138.todo",
        "Moodiary|ZhuJHua/moodiary|生活|写心情日记，回顾每天的情绪变化|cn.yooss.moodiary",
        "StudyDesk|Limecore-Studio/StudyDesk|效率|记录学习进度，安排下一次复习|com.StudyDesk.app",
        "bilimiao|10miaomiao/bilimiao2|影音|浏览哔哩哔哩视频，回看往期内容|com.a10miaomiao.bilimiao",
        "Activity Manager|sdex/ActivityManager|开发|查看应用的 Activity，创建启动快捷方式|com.activitymanager",
        "Pixel Wheels|agateau/pixelwheels|游戏|在俯视赛道上驾驶像素赛车竞速|com.agateau.tinywheels.android",
        "Hail|aistra0528/Hail|工具|暂时冻结不常用的应用，使用前再恢复|com.aistra.hail",
        "Amaze File Manager|TeamAmaze/AmazeFileManager|文件|浏览手机目录，复制、移动和整理文件|com.amaze.filemanager",
        "Sharing|Ammar64/Sharing|文件|用浏览器在局域网内接收文件和应用|com.ammar.sharing",
        "GPSTest|barbeau/gpstest|地图|检查定位状态、卫星信号和定位精度|com.android.gpstest.osmdroid",
        "AirLyrics|AirLyrics/AirLyrics|音频|悬浮显示同步歌词，调整字体和时间偏移|com.andsi.airlyrics",
        "Messages|an1ndra/Messages|社交|收发手机短信，按联系人查阅对话|com.anindra.messages",
        "Libre Contacts Backup|AshkanRafiee/Libre-Contacts-Backup|工具|离线备份联系人，可为备份文件加密|com.ashkanrafiee.librecontactsbackup",
        "Delta Chat|deltachat/deltachat-android|社交|使用电子邮件账户收发聊天消息和附件|com.b44t.messenger",
        "Parked|Bartixxx32/Parked|地图|车载蓝牙断开时记录停车位置，方便找车|com.bartixxx.parked",
        "BeatBridge|brandonp2412/BeatBridge|音频|连接指定蓝牙设备后自动播放音乐|com.beatbridge",
        "Clock|BlackyHawky/Clock|日程|在闹钟、世界时钟、秒表和计时器之间切换|com.best.deskclock",
        "Squircle CE|massivemadness/Squircle-CE|开发|用语法高亮编辑多种语言的代码文件|com.blacksquircle.ui",
        "BlockDrop|brandonp2412/BlockDrop|游戏|移动和旋转下落方块，填满整行得分|com.blockdrop.game",
        "Compass|Kr0oked/Compass|地图|利用手机传感器查看方向和方位角|com.bobek.compass",
        "Metronome|Kr0oked/Metronome|音频|调整节拍和速度，辅助乐器练习|com.bobek.metronome",
        "Tuner|Kr0oked/Tuner|音频|通过麦克风识别音高，给乐器调音|com.bobek.tuner",
        "Just (Video) Player|moneytoo/Player|影音|打开本地视频，选择音轨和字幕|com.brouken.player",
        "Capy Reader|jocmp/capyreader|阅读|订阅 RSS 信息源，集中阅读新文章|com.capyreader.app",
        "RustDesk|rustdesk/rustdesk|工具|连接自己的远程电脑，查看并操作桌面|com.carriez.flutter_hbb",
        "BasicSync|chenxiaolong/BasicSync|文件|在安卓设备上通过 Syncthing 同步文件夹|com.chiller3.basicsync",
        "Liseur|chmouel/liseur|阅读|阅读 EPUB 电子书，离线收听有声书|com.chmouel.liseur",
        "DeadHash|CodeDead/DeadHash-android|文件|计算文件摘要，核对下载文件是否完整|com.codedead.deadhash",
        "Weather Radar|dh4/WeatherRadar|地图|查看实时天气雷达图和降水移动方向|com.danhasting.radar",
        "OpenCalc|clementwzk/OpenCalc|工具|进行日常算术和科学计算|com.darkempire78.opencalculator",
        "Daily You|Demizo/Daily_You|生活|用短文和照片记录每天的生活|com.demizo.daily_you",
        "DuckDuckGo Privacy Browser|duckduckgo/Android|工具|浏览网页，查看网站的跟踪保护信息|com.duckduckgo.mobile.android",
        "PCAPdroid|emanuele-f/PCAPdroid|开发|查看本机应用的网络连接与流量统计|com.emanuelef.remote_capture",
        "LogFox|F0x1d/LogFox|开发|在手机上筛选和查看 Android 系统日志|com.f0x1d.logfox",
        "Vectura Garage|fearmikey/Vectura-Garage|生活|按车辆记录油耗、保养里程和费用|com.fearmikey.garage",
        "Broccoli|flauschtrud/broccoli|生活|收藏食谱，整理食材和烹饪步骤|com.flauschcode.broccoli",
        "Grace Launcher|Galaxy-rio/GraceLauncher|工具|用简洁的主屏幕整理常用应用|com.galaxyrio.gracelauncher",
        "Sudoku You|Galaxy-rio/SudokuYou|游戏|在手机上填写数独，练习逻辑推理|com.galaxyrio.sudokusolver",
        "AVNC|gujjwal00/avnc|工具|通过 VNC 连接和控制自己的远程桌面|com.gaurav.avnc",
        "Xtra|crackededed/Xtra|影音|浏览 Twitch 直播频道和视频|com.github.andreyasadchy.xtra",
        "Noice|trynoice/android-app|音频|混合雨声等环境音，设置专注或休息时间|com.github.ashutoshgngwr.noice",
        "Syncthing-Fork|researchxxl/syncthing-android|文件|在多台设备间同步指定目录的文件|com.github.catfriend1.syncthingfork",
        "Screenshot Tile (NoRoot)|cvzi/ScreenshotTile|工具|从快捷设置面板触发屏幕截图|com.github.cvzi.screenshottile",
        "croc|howeyc/crocgui|文件|通过一次性短码在设备间传递文件|com.github.howeyc.crocgui",
        "Coffee|mueller-ma/Coffee|工具|临时保持屏幕常亮，方便阅读或演示|com.github.muellerma.coffee",
        "Stopwatch|mueller-ma/Stopwatch|日程|用秒表测量时长，记录分段时间|com.github.muellerma.stopwatch",
        "SilverDict|Crissium/SilverDict-mobile|阅读|连接 SilverDict 服务器查询单词释义|com.gmail.blandilyte.silverdict",
        "Sky Map|sky-map-team/stardroid|地图|将手机指向天空，辨认星座和行星|com.google.android.stardroid",
        "openScale|oliexdev/openScale|生活|保存体重测量记录，查看变化趋势|com.health.openscale",
        "Libre Camera|iakdis/librecamera|影音|使用相机拍照和录制视频|com.iakmds.librecamera",
        "Chinese Converter|fei0316/OpenCC-android-app|工具|转换简体和繁体中文文本|com.iatfei.tsconverter",
        "PlainApp|plainhub/plain-app|文件|在电脑浏览器中管理手机上的照片和文件|com.ismartcoding.plain",
        "Classic Tic Tac Toe|Itsfrz/TicTacToe|游戏|在九宫格中与对手轮流落子，抢先连成一线|com.itsfrz.tictactoe",
        "CPU Info|kamgurgul/cpu-info|开发|查看手机处理器、内存和系统信息|com.kgurgul.cpuinfo",
        "KeePassDX Passkey Vault|Kunzisoft/KeePassDX|工具|在本地打开和管理 KeePass 密码库|com.kunzisoft.keepass.libre",
        "Trail Sense|kylecorry31/Trail-Sense|地图|在离线环境下使用指南针和户外导航工具|com.kylecorry.trail_sense",
        "Material Notes|maelchiotti/LocalMaterialNotes|效率|分类保存文字笔记，随时搜索和编辑|com.maelchiotti.localmaterialnotes",
        "Food You|maksimowiczm/FoodYou|生活|记录每日饮食和营养摄入|com.maksimowiczm.foodyou",
        "Booming Music|mardous/BoomingMusic|音频|播放本地音乐，管理专辑和播放列表|com.mardous.booming",
        "NekoVideo|FellipitoPV/NekoVideo|影音|按文件夹播放本地视频，支持 DLNA 投屏|com.nkls.nekovideo",
        "Noty|usamaiqb/noty|效率|把重要便签固定在通知栏中|com.noty.app",
        "Cofi|rozPierog/Cofi|生活|按咖啡冲煮步骤计时，记录每次冲泡|com.omelan.cofi",
        "ownCloud|owncloud/android|文件|连接自己的 ownCloud，管理云端文件|com.owncloud.android",
        "PaperKnife+|potatameister/PaperKnifePlus|文件|在本地合并、拆分和旋转 PDF 页面|com.paperknifeplus.app",
        "AudioAnchor|flackbash/AudioAnchor|音频|保存播客和有声书的播放进度|com.prangesoftwaresolutions.audioanchor",
        "Flex|brandonp2412/Flex|生活|记录训练动作、组数和休息时间|com.presley.flexify",
        "Track & Graph|SamAmco/track-and-graph|生活|自定义记录项目，用图表回顾习惯变化|com.samco.trackandgraph",
        "GoDroid|samthegliderpilot/GoDroid|游戏|与朋友对弈围棋，或与 GnuGo 练习|com.samthegliderpilot.godroid",
        "CountAway|santirodriguez/CountAway|日程|为重要日期设置倒计时和桌面组件|com.santiagorodriguez.countaway",
        "PodAura|SkyD666/PodAura|阅读|订阅播客和 RSS，下载节目离线收听|com.skyd.anivu",
        "Chrono|vicolo-dev/chrono|日程|设置多个闹钟，用计时器安排日常活动|com.vicolo.chrono",
        "WiFiAnalyzer|VREMSoftwareDevelopment/WifiAnalyzer|工具|对比附近无线网络的信号强度和信道|com.vrem.wifianalyzer",
        "Jiyue Notes|limitcool/jiyue|效率|用双向链接组织多套 Markdown 笔记|cool.jiyue.jiyue_mobile",
        "Binary Eye|markusfisch/BinaryEye|工具|扫描二维码和条形码，查看编码内容|de.markusfisch.android.binaryeye",
        "Shader Editor|markusfisch/ShaderEditor|开发|在手机上编辑 GLSL 着色器并预览效果|de.markusfisch.android.shadereditor",
        "Freebloks|shlusiak/Freebloks-Android|游戏|在棋盘上放置不同形状的拼块争夺空间|de.saschahlusiak.freebloks",
        "Street­Complete|streetcomplete/StreetComplete|地图|回答附近地点的问题，补充开放地图信息|de.westnordost.streetcomplete",
        "Aves Libre|deckerst/aves|影音|浏览相册，检查照片拍摄参数和位置|deckers.thibault.aves.libre",
        "Shelf|shelf-books/android|阅读|查找书籍，记录阅读进度并离线阅读|dev.tn3w.shelf",
        "Permission Pilot|d4rken-org/permission-pilot|工具|按权限查看哪些应用具有相应访问能力|eu.darken.myperm",
        "SD Maid 2/SE|d4rken-org/sdmaid-se|工具|分析存储空间，审阅并清理应用残留|eu.darken.sdmse",
        "Komi Store|komi-store/komi-store|工具|发现 GitHub 开源应用，管理下载和版本更新|zed.rainxch.githubstore",
    };
    static final String OWNER="George01230123";
    static boolean byAuthor(String repo){return repo.regionMatches(true,0,OWNER+"/",0,OWNER.length()+1);}
    static List<String[]> featured(String filter,String keyword,String pin){
        List<String[]> rows=select(filter,keyword,pin);
        rows.removeIf(a->byAuthor(a[1]));
        return rows;
    }
    static final String[] GROUPS={"全部","本作者项目","工具","阅读","效率","影音","文件","日程","音频","开发","地图","生活","游戏","社交"};
    static boolean belongs(String[] a,String filter){
        if(filter.equals("全部")||filter.equals(a[2]))return true;
        return switch(filter){
            case "文件" -> a[0].equals("LocalSend")||a[0].equals("Fossify Files")||a[0].equals("Fossify Gallery");
            case "日程" -> a[0].contains("Calendar")||a[0].equals("Etar")||a[0].equals("Tasks.org");
            case "音频" -> a[0].equals("Auxio")||a[0].equals("AntennaPod")||a[0].equals("NewPipe");
            case "开发" -> a[0].equals("GitHub Hub")||a[0].equals("Termux");
            case "地图" -> a[0].equals("Organic Maps");
            default -> false;
        };
    }
    static int compareVersion(String installed,String tag){
        String pattern="(?i)v?[0-9]{1,9}(?:[.][0-9]{1,9}){1,3}";
        if(tag.matches("(?i)v?[0-9.]+-rc[0-9]{1,6}")){
            if(!installed.matches("(?i)v?[0-9.]+-rc[0-9]{1,6}"))return -2;
            String[] from=installed.toLowerCase(Locale.ROOT).split("-rc");
            String[] to=tag.toLowerCase(Locale.ROOT).split("-rc");
            int cmp=compareVersion(from[0],to[0]);
            return cmp==0?Integer.compare(Integer.parseInt(to[1]),Integer.parseInt(from[1])):cmp;
        }
        String base=installed.replaceFirst("-(preview|beta|alpha|rc)[0-9.]*$","");
        if(!base.matches(pattern)||!tag.matches(pattern))return -2;
        String[] x=base.replaceFirst("^[vV]","").split("[.]"),y=tag.replaceFirst("^[vV]","").split("[.]");
        for(int i=0;i<Math.max(x.length,y.length);i++){
            int cmp=Integer.compare(i<y.length?Integer.parseInt(y[i]):0,i<x.length?Integer.parseInt(x[i]):0);
            if(cmp!=0)return cmp;
        }
        return base.equals(installed)?0:1;
    }
    static List<String[]> select(String filter,String keyword,String pin){
        List<String[]> results=new ArrayList<>();
        String q=keyword.trim().toLowerCase(Locale.ROOT);
        for(String row:APPS){
            String[] entry=row.split("\\|");
            if(!belongs(entry,filter))continue;
            if(!row.toLowerCase(Locale.ROOT).contains(q))continue;
            if(pin.equals(entry[1]))results.add(0,entry);else results.add(entry);
        }
        return results;
    }
}
