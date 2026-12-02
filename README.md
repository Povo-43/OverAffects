# OverAffects

クロスプラットフォーム型モーショングラフィックスエディタ（After Effects 風 2D コンポジット・モーショングラフィックス制作アプリケーション）。

## 概要

- 言語: C# / .NET 10
- UI: Avalonia UI
- MVVM: CommunityToolkit.Mvvm
- 2D 描画: SkiaSharp
- 動画・音声処理: FFmpeg (FFmpeg.AutoGen)
- データ保存: JSON (System.Text.Json)
- プロジェクト形式: 独自拡張子 `.oaffects` (ZIP アーカイブ)
- キャッシュ管理: SQLite (Microsoft.Data.Sqlite) + メモリキャッシュ
- テスト: xUnit
- CI/CD: GitHub Actions

## 対応プラットフォーム

Windows / Linux / Android（同一ソリューション・共通 UI 体系）

## ソリューション構成

| プロジェクト | 責務 | 依存先 |
|---|---|---|
| MotionStudio.Core | プロジェクト/コンポジション/レイヤー/トランスフォーム/アニメーション/キーフレーム/エフェクト/タイムラインエンジン | (UI 非依存) |
| MotionStudio.Rendering | レンダリング抽象化 / Skia レンダラー / フレームバッファ / レンダーキャッシュ / コンポジションレンダラー | Core |
| MotionStudio.Media | FFmpeg 連携 / デコード・エンコード / 音声波形生成 / メディア管理 | Core |
| MotionStudio.Storage | プロジェクト保存/読み込み / JSON シリアライズ / ZIP アーカイブ / オートセーブ / キャッシュ | Core |
| MotionStudio.Platform | プラットフォーム固有処理 (Windows/Linux/Android) | Core |
| MotionStudio.App | Avalonia UI / ビュー・ビューモデル / 入力処理 | Core, Rendering, Media, Storage, Platform |

依存関係は単方向（Core → Rendering/Media/Storage/Platform → App）に保たれており、Core は Avalonia やプラットフォーム固有コードを参照しません。

## ビルド方法

```bash
# .NET 10 SDK が必要
dotnet restore MotionStudio.slnx
dotnet build MotionStudio.slnx -c Release
dotnet test MotionStudio.slnx -c Release
```

プラットフォーム別発行例:

```bash
dotnet publish src/MotionStudio.App/MotionStudio.App.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64
dotnet publish src/MotionStudio.App/MotionStudio.App.csproj -c Release -r linux-x64 --self-contained false -o publish/linux-x64
```

Android:

```bash
dotnet workload install android
dotnet publish src/MotionStudio.App/MotionStudio.App.csproj -c Release -f net10.0-android
```

## アーキテクチャの主要概念

- **時間管理**: 浮動小数点秒に依存せず、整数ティック (`MotionStudio.Core.Time`, 1 ティック = 1 マイクロ秒) を一次的な表現とする。
- **レイヤー**: Image / Video / Audio / Text / Shape / Solid / Null / Composition / Adjustment。共通属性（表示/非表示、ロック、不透明度、トランスフォーム、エフェクト、開始/終了時間、親レイヤー）を持つ。
- **アニメーション**: Hold / Linear / Bezier / Ease In / Ease Out / Ease In/Out。Graph Editor 将来対応のデータ構造 (`AnimationCurve` + `Keyframe`)。
- **レンダリング**: プレビュー用と最終書き出し用を分離。レンダリング処理と UI スレッドを分離。GPU リソースを不用意に CPU メモリへコピーしない。
- **エフェクト**: ノード形式。Gaussian Blur / Glow / Drop Shadow / Color Correction / Brightness/Contrast / Saturation / Noise / Displacement。CPU/GPU 処理とキーフレーム対応。
- **プロジェクトファイル**: `.oaffects` (ZIP)。`manifest.json` / `assets/` / `thumbnails/` / `preview/`。バージョン管理とデータ移行、相対パス素材に対応。

## 開発フェーズ（仕様書より）

- Phase 1: プロジェクト作成、画像読み込み、テキスト・図形レイヤー、Composition Viewer、Transform、Timeline、Keyframe、再生、MP4 書き出し、GitHub Actions リリース経路
- Phase 2: Bezier 補間、Graph Editor、親子レイヤー、Null Layer、Mask、Blend Mode、Precomposition
- Phase 3: 動画レイヤー、音声レイヤー、音声波形、動画トリミング、音声同期
- Phase 4: エフェクトシステム、GPU 高速化、外部プラグイン
- Phase 5: 3D レイヤー、カメラ、パーティクル、エクスプレッション

## GitHub Actions リリース

タグ `v*` をプッシュすると `release.yml` が実行され、以下を GitHub Release に添付します:

- Windows (win-x64) インストーラー (.exe)
- Linux (linux-x64) ビルド実行ファイル
- Android APK (署名鍵は `ANDROID_KEYSTORE_BASE64` / `ANDROID_KEY_PASSWORD` / `ANDROID_KEY_ALIAS` シークレットを使用)
- Debian パッケージ (.deb)
- AppImage

署名鍵はリポジトリの **Settings → Secrets and variables → Actions** に登録してください。

## ライセンス

MIT License
