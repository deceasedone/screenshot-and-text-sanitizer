#!/bin/sh
# Builds once, then runs the slow image tests and the rest side by side.
cd "$(dirname "$0")" || exit 1
out=$(mktemp -d)
if ! dotnet build tests/Sanitizer.Tests -v q --nologo > "$out/build" 2>&1; then grep error "$out/build" | sort -u | head -20; exit 1; fi
grep warn "$out/build" | sort -u | head; rm "$out/build"
run() { dotnet test tests/Sanitizer.Tests --no-build --nologo --filter "$2" > "$out/$1" 2>&1; }
run a 'FullyQualifiedName~ImageRedactor&DisplayName~Segoe' &
run b 'FullyQualifiedName~ImageRedactor&DisplayName!~Segoe&DisplayName!~full_hd' &
run d 'DisplayName~full_hd' &
run c 'FullyQualifiedName!~ImageRedactor' &
wait
grep -hvE '^\s*at |^\s*$|^Test run|test files matched|Stack Trace|\[xUnit' "$out"/* | cut -c1-900
rm -r "$out"
