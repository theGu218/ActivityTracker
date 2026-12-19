# 在项目根目录执行 python -m PyInstaller packaging/ActivityTracker.spec
from pathlib import Path

root = Path(SPECPATH).parent
a = Analysis(
    [str(root / "main.py")],
    pathex=[str(root)],
    datas=[(str(root / "web"), "web"), (str(root / "changelog.md"), ".")],
    hiddenimports=["win32com.shell.shell", "win32com.shell.shellcon"],
    excludes=["tkinter", "matplotlib", "numpy", "IPython", "pytest"],
)
pyz = PYZ(a.pure)
exe = EXE(pyz, a.scripts, [], exclude_binaries=True, name="ActivityTracker",
          console=False, upx=False)
coll = COLLECT(exe, a.binaries, a.datas, name="ActivityTracker", upx=False)
