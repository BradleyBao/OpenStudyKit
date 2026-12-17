#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 4 ]]; then
    printf 'Usage: bash %s <Participant|Studio> <version> <publish-dir> <package-dir>\n' "$0" >&2
    exit 1
fi

project="$1"
version="${2%%-*}"
publish_dir="$3"
package_dir="$4"
case "$project" in
    Participant) component=participant ;;
    Studio) component=studio ;;
    *) printf 'Unknown desktop project: %s\n' "$project" >&2; exit 1 ;;
esac
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    printf 'Invalid app version: %s\n' "$2" >&2
    exit 1
fi
if [[ ! -x "$publish_dir/$project" ]]; then
    printf 'Missing published executable: %s\n' "$publish_dir/$project" >&2
    exit 1
fi

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
icon_source="$repo/$project/Assets/openstudykit-$component.png"
mkdir -p "$package_dir"
if [[ -e "$package_dir/$project.app" ]]; then
    printf 'App bundle already exists: %s\n' "$package_dir/$project.app" >&2
    exit 1
fi
work="$(mktemp -d "$package_dir/.bundle.XXXXXX")"
trap 'rm -rf "$work"' EXIT
bundle="$work/$project.app"
contents="$bundle/Contents"
iconset="$work/AppIcon.iconset"
mkdir -p "$contents/MacOS" "$contents/Frameworks" "$contents/Resources" "$iconset"

# Keep native libraries and resources in their standard bundle directories.
# .NET host versions look for the runtime beside the executable or the resolved managed assembly.
shopt -s dotglob
for item in "$publish_dir"/*; do
    name="${item##*/}"
    case "$name" in
        "$project") destination=MacOS ;;
        *.dylib) destination=Frameworks ;;
        *) destination=Resources ;;
    esac
    bundled_item="$contents/$destination/$name"
    ditto "$item" "$bundled_item"
    if [[ "$destination" != MacOS ]]; then
        ln -s "../$destination/$name" "$contents/MacOS/$name"
    fi
    if [[ "$destination" == Frameworks ]]; then
        ln -s "../Frameworks/$name" "$contents/Resources/$name"
        if ! codesign --verify "$bundled_item" 2>/dev/null; then
            codesign --force --sign - "$bundled_item"
        fi
    fi
done

for size in 16 32 128 256 512; do
    retina_size=$((size * 2))
    sips -z "$size" "$size" "$icon_source" --out "$iconset/icon_${size}x${size}.png" >/dev/null
    sips -z "$retina_size" "$retina_size" "$icon_source" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$contents/Resources/AppIcon.icns"

cat > "$contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>$project</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon.icns</string>
    <key>CFBundleIdentifier</key>
    <string>org.openstudykit.$component</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>$project</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>$version</string>
    <key>CFBundleVersion</key>
    <string>$version</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF
plutil -lint "$contents/Info.plist"
# Replace the app host's standalone signature with an ad-hoc signature for the bundle.
codesign --force --sign - "$bundle"
codesign --verify --deep --strict "$bundle"
mv "$bundle" "$package_dir/"
