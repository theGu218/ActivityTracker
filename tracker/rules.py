"""只持久化软件标识和用户规则，不读取窗口标题。"""
GROUPS = {
    "mumu": ("mumunxmain.exe", "mumuplayer.exe", "nemuplayer.exe", "mumuplayerglobal.exe"),
    "steam": ("steam.exe", "steamwebhelper.exe"),
    "wechat": ("wechat.exe", "weixin.exe", "wechatappex.exe"),
    "qq": ("qq.exe", "qqnt.exe"),
}
MEMBERS = {exe: key for key, names in GROUPS.items() for exe in names}
HELPERS = {"steamwebhelper.exe", "wechatappex.exe"}
MUMU_SERVICES = {"mumunxservice.exe", "mumuremoteservice.exe", "mumuupdater.exe"}
NAMES = {
    "code.exe": "Visual Studio Code", "msedge.exe": "Microsoft Edge",
    "chrome.exe": "Google Chrome", "firefox.exe": "Firefox",
    "pycharm64.exe": "PyCharm", "mumu": "MuMu 模拟器", "steam": "Steam",
    "wechat": "微信", "qq": "QQ", "cloudmusic.exe": "网易云音乐",
    "qqmusic.exe": "QQ 音乐", "genshinimpact.exe": "原神", "taptap.exe": "TapTap",
    "steam++.exe": "Steam++", "explorer.exe": "资源管理器", "notepad.exe": "记事本",
}
KEYWORDS = {
    "开发": ("pycharm", "code", "devenv", "idea64"),
    "办公": ("notepad", "winword", "excel", "powerpnt", "photoshop", "wps"),
    "浏览器": ("chrome", "firefox", "edge", "brave"),
    "娱乐": ("cloudmusic", "qqmusic", "spotify", "vlc"),
    "社交": ("qq", "wechat", "weixin", "kook"),
    "游戏": ("steam", "genshin", "honkai", "starrail", "wuthering", "mumu", "lol", "rdr2", "taptap"),
}


def identify(exe, aliases):
    name = exe.casefold()
    return aliases.get(name, MEMBERS.get(name, name))


def eligible(exe, aliases):
    name = exe.casefold()
    if name in MUMU_SERVICES and identify(name, aliases) == "mumu":
        return False
    return name not in HELPERS and ("mumu" not in name or name in MEMBERS or name in aliases)


def describe(key, settings):
    custom = settings.get("apps", {}).get(key, {})
    default = next((cat for cat, words in KEYWORDS.items() if any(w in key for w in words)), "其他")
    return {"name": custom.get("name") or NAMES.get(key, key.removesuffix(".exe")),
            "category": custom.get("category") or default}
