#!/bin/bash
set -euo pipefail

platform=$(cd "$(dirname "$0")" && pwd)
repo=$(dirname "$platform")
output="$platform/build"
release=false
if (( $# > 0 )); then
  if [[ $# != 1 || $1 != --release ]]; then
    echo "用法：$0 [--release]" >&2
    exit 2
  fi
  release=true
  output="$output/release"
  : "${SIGNING_IDENTITY:?发布构建需要完整的 Developer ID Application 证书名称}"
  : "${NOTARY_PROFILE:?发布构建需要 notarytool 的钥匙串凭据名称}"
  identity_pattern='^Developer ID Application: .+ \([A-Z0-9]{10}\)$'
  if ! [[ $SIGNING_IDENTITY =~ $identity_pattern ]]; then
    echo "SIGNING_IDENTITY 应为 Developer ID Application: 持有人 (团队ID) 的完整名称。" >&2
    exit 2
  fi
  # Select the exact Keychain identity. codesign also accepts partial names.
  signing_hash=$(security find-identity -v -p codesigning | awk -F '"' '
    $2 == ENVIRON["SIGNING_IDENTITY"] && !found {
      sub(/^[[:space:]]*[0-9]+\)[[:space:]]+/, "", $1)
      sub(/[[:space:]]+$/, "", $1)
      print $1
      found = 1
    }')
  if ! [[ $signing_hash =~ ^[[:xdigit:]]{40}$ ]]; then
    echo "钥匙串中找不到与 SIGNING_IDENTITY 匹配的有效签名身份和私钥。" >&2
    exit 1
  fi
  xcrun --find notarytool >/dev/null
  xcrun --find stapler >/dev/null
fi
mkdir -p "$output"
stage=$(mktemp -d "$output/.stage.XXXXXX")
trap 'rm -rf "$stage"' EXIT

app="$stage/ReiboType.app"
resources="$app/Contents/Resources"
mkdir -p "$app/Contents/MacOS" "$resources"
cp "$platform/Info.plist" "$app/Contents/Info.plist"
minimum=$(plutil -extract LSMinimumSystemVersion raw "$app/Contents/Info.plist")

(
  cd "$repo/web"
  npm ci --include=dev --engine-strict --no-fund --no-audit
  npm run build -- --mode macos --outDir "$resources/Web" --emptyOutDir
)

cp "$repo/LICENSE" "$repo/assets/"*.LICENSE.txt "$resources/"
cp "$repo/web/node_modules/vue/LICENSE" "$resources/Vue.LICENSE.txt"

iconset="$stage/ReiboType.iconset"
mkdir "$iconset"
for size in 16 32 128 256 512; do
  for scale in 1 2; do
    pixels=$((size * scale))
    name="icon_${size}x${size}"
    if [[ $scale == 2 ]]; then name+="@2x"; fi
    sips -z "$pixels" "$pixels" "$repo/assets/ReiboMark.png" --out "$iconset/$name.png" >/dev/null
  done
done
iconutil -c icns "$iconset" -o "$resources/ReiboType.icns"

xcrun --sdk macosx swiftc -O -target "arm64-apple-macos$minimum" \
  "$platform"/Sources/*.swift -o "$app/Contents/MacOS/ReiboType"
archive="ReiboType-macOS-arm64.zip"
if [[ $release == true ]]; then
  codesign --force --options runtime --timestamp --sign "$signing_hash" "$app"
  # Require an Apple-issued Developer ID Application certificate on the signed app.
  codesign --verify --strict -R='anchor apple generic and certificate leaf[field.1.2.840.113635.100.6.1.13] exists' "$app"
  ditto -c -k --sequesterRsrc --keepParent "$app" "$stage/submission.zip"

  report="$stage/notarization.plist"
  submit_exit=0
  xcrun notarytool submit "$stage/submission.zip" --keychain-profile "$NOTARY_PROFILE" \
    --wait --output-format plist >"$report" || submit_exit=$?
  if ! status=$(plutil -extract status raw "$report" 2>/dev/null); then status="未收到状态"; fi
  if [[ $submit_exit != 0 || $status != Accepted ]]; then
    printf 'Apple 公证未成功（%s）。\n' "$status" >&2
    if submission_id=$(plutil -extract id raw "$report" 2>/dev/null); then
      printf '查看提交日志：xcrun notarytool log %q --keychain-profile %q\n' "$submission_id" "$NOTARY_PROFILE" >&2
    fi
    exit 1
  fi

  xcrun stapler staple "$app"
  xcrun stapler validate "$app"
  spctl --assess --type execute --verbose=2 "$app"
  ditto -c -k --sequesterRsrc --keepParent "$app" "$stage/$archive"
  ditto -x -k "$stage/$archive" "$stage/unpacked"
  xcrun stapler validate "$stage/unpacked/ReiboType.app"
else
  codesign --force --sign - "$app"
  codesign --verify --strict "$app"
  ditto -c -k --keepParent --norsrc "$app" "$stage/$archive"
fi
rm -rf "$output/ReiboType.app"
mv "$app" "$output/ReiboType.app"
mv -f "$stage/$archive" "$output/$archive"
printf '应用：%s\n压缩包：%s\n' "$output/ReiboType.app" "$output/$archive"
