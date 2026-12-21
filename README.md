# claudecharclock

オレンジのドット絵キャラクター「Clawd」がいる、Windows 用のアナログ時計アプリです。

- 常にほかのウィンドウより手前に表示できます（右クリック →「最前面に表示」）
- 枠の端をドラッグ、マウスホイール、または右クリック →「サイズ」（小・中・大・特大）で大きさを変えられます。時計はいつも正方形です
- 時計をドラッグすると移動できます。位置・大きさ・最前面の設定は次回も引き継がれます
- タスクバー右下（通知領域）のアイコンからもメニューを開けます。「Windows の起動時に表示」「終了」もここにあります
- Clawd は 1 分ごとにぴょんと跳ねます

## ビルド

Windows に標準で入っている C# コンパイラ（.NET Framework 4）を使うので、追加のインストールは不要です。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

`bin\ClawdClock.exe` ができます。

## インストール / アンインストール

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

`%LOCALAPPDATA%\Programs\ClawdClock` に配置し、スタートメニューに「Clawd 時計」を追加して起動します。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1
```

※ ファンが作った非公式のアプリです。
