# SecureLink v1.0.2 (beta)

[中文](RELEASE-1.0.2.zh-CN.md) · [日本語](RELEASE-1.0.2.ja.md)

Released: 2026-12-04 · Previous: [v1.0.1](RELEASE-1.0.1.md)

SecureLink v1.0.2 adds a desktop window and an event log. The transfer protocol is unchanged.

## What's new

### A window of its own

SecureLink now ships a desktop window (`sltui`) next to the command line (`slt`):

    slt ui

It shows, live and in one place: the listening address and port, the receive directory,
the last peer, the last file or bundle name with its size and landing path, and a running
list of recent actions.

### Every action leaves a trace

Each send, receive and failure now appends one entry to `~/.securelink/events.xml`.
When you close a trusted connection, the local agent can read that log and know exactly
which files arrived and where they were saved — and decide what to do with temporary files.

    slt events             # last 20 actions
    slt events --count 50  # last 50

### State survives a reset

`slt status` now reports work status — who you last talked to, what was transferred, whether
it succeeded — stored in `~/.securelink/status.xml`. This survives `wb reset`, a new session,
or a terminal restart. The connection ends only when **the peer cancels** or **the owner
explicitly says so**. A failed transfer is recorded too, with its reason.

## Important: the package is much larger

| | v1.0.1 | v1.0.2 |
|---|---|---|
| macOS package | tens of KB | about 11 MB |
| Windows package | tens of KB | about 9.3 MB |

The window uses Avalonia, a cross-platform UI framework that brings its own runtime
libraries. **The command line alone is still small and dependency-free** — if you only
need the CLI, the window executable is never started.

## Assets

| File | SHA-256 |
|---|---|
| `securelink-1.0.2-macos-arm64.tar.gz` | `994993cc553d9f5deb9059f818cd31e9d1c55a33db8d674975a672dc2e7a18db` |
| `securelink-1.0.2-winx64.tar.gz` | `6969e32d92677b7f460b78a40055340790d191de3afcc6c8335f13e6578059fd` |

Each archive also ships a matching `.sha256` file in the form `<hash>  <file>`.

## Running it

Requires the **.NET 10 Runtime** (not the SDK): <https://dotnet.microsoft.com/download>

    tar -xzf securelink-1.0.2-macos-arm64.tar.gz -C ./securelink
    cd securelink
    ./slt.sh status        # command line
    ./sltui              # desktop window

On Windows, unpack the `winx64` archive and use `.cmd` launchers and `.exe` binaries.

## Known limitations

- The window polls its state files once per second; it does not push.
- The event log keeps the most recent 500 entries.
- Transfer and gate state live in the user home directory, not in the repository.

## Upgrade notes

Drop-in replacement. Existing state files are read as-is; new fields default to empty.
