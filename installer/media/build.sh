#!/usr/bin/env bash
set -euo pipefail

recipe=$(cd "$(dirname "$0")" && pwd)
output=$(realpath -m "$1")
source_output=$(realpath -m "$2")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
jobs=$(getconf _NPROCESSORS_ONLN)
host=x86_64-w64-mingw32
prefix="$work/prefix"
sources="$work/VibeTower-FFmpeg-source"
mkdir -p "$output" "$(dirname "$source_output")" "$prefix" "$sources"

while read -r archive digest url; do
    if [[ ! -f "$recipe/$archive" ]]; then
        curl --fail --silent --show-error --location --retry 3 "$url" -o "$sources/$archive"
    else
        cp "$recipe/$archive" "$sources/$archive"
    fi
    (cd "$sources" && printf '%s  %s\n' "$digest" "$archive" | sha256sum --check)
    name="${archive%%.*}"
    mkdir "$work/$name"
    tar -xf "$sources/$archive" --strip-components=1 -C "$work/$name"
done < "$recipe/sources.tsv"
cp "$recipe/build.sh" "$recipe/sources.tsv" "$recipe/NOTICE.txt" "$sources"

(
    cd "$work/x264"
    ./configure --host="$host" --cross-prefix="$host-" --prefix="$prefix" --enable-static --disable-cli
    make -j"$jobs"
    make install
)
(
    cd "$work/vpx"
    CROSS="$host-" ./configure --target=x86_64-win64-gcc --prefix="$prefix" \
        --disable-examples --disable-tools --disable-docs --disable-unit-tests --disable-vp8 \
        --disable-shared --enable-static
    make -j"$jobs"
    make install
)
for library in webp opus; do
    (
        cd "$work/$library"
        ./configure --host="$host" --prefix="$prefix" --disable-shared --enable-static
        make -j"$jobs"
        make install
    )
done

(
    cd "$work/zlib"
    make -j"$jobs" -f win32/Makefile.gcc PREFIX="$host-" libz.a
    cp libz.a "$prefix/lib/"
    cp zlib.h zconf.h "$prefix/include/"
)

(
    cd "$work/ffmpeg"
    PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig" ./configure \
        --enable-cross-compile --cross-prefix="$host-" --arch=x86_64 --target-os=mingw32 \
        --cc="$host-gcc-posix" --pkg-config=pkg-config --pkg-config-flags=--static --extra-cflags="-I$prefix/include" --extra-ldflags="-static -L$prefix/lib" \
        --disable-autodetect --disable-network --disable-doc --disable-debug --disable-programs --enable-ffmpeg \
        --enable-zlib --enable-gpl --enable-libx264 --enable-libvpx --enable-libwebp --enable-libopus || { tail -100 ffbuild/config.log; exit 1; }
    make -j"$jobs" ffmpeg.exe
    "$host-strip" ffmpeg.exe
    cp ffmpeg.exe "$output/"
    cp COPYING.GPLv2 "$output/FFmpeg-LICENSE.txt"
)
cp "$recipe/NOTICE.txt" "$output/FFmpeg-NOTICE.txt"
cp "$work/x264/COPYING" "$output/x264-LICENSE.txt"
cp "$work/vpx/LICENSE" "$output/libvpx-LICENSE.txt"
cp "$work/vpx/PATENTS" "$output/libvpx-PATENTS.txt"
cp "$work/webp/COPYING" "$output/libwebp-LICENSE.txt"
cp "$work/webp/PATENTS" "$output/libwebp-PATENTS.txt"
cp "$work/opus/COPYING" "$output/opus-LICENSE.txt"
cp "$work/zlib/LICENSE" "$output/zlib-LICENSE.txt"
tar -czf "$source_output" -C "$work" VibeTower-FFmpeg-source
