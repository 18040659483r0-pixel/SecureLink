# SecureLink v1.1.1 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.ja.md)

Released: 2026-12-06 · Previous: [v1.0.2](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.0.2.md)

This release adds a peer registry with an explicit direction, a side-effect-free probe, and makes the desktop window mandatory before serving.

## What changed

- **Peer registry.** slt peers lists every peer this machine has exchanged files with: first and last contact, last kind and name, bytes, outcome, send and receive counts. Kept in the user home directory under .securelink/peers.xml.
- **Side-effect-free probe.** slt peers --probe asks each peer for its platform and version. It transfers no file, changes no state, writes no event; the platform and version are recorded so a later transfer can tell "the peer is still on an old build" before anything moves.
- **Inbound records are skipped.** When a peer connects to this machine, the recorded endpoint is that peer's ephemeral port and cannot be dialled back. The registry now marks the direction (outbound vs inbound), and the probe skips inbound records with an explanation instead of reporting a false failure.
- **Two-pane status.** slt status separates this machine's listener (address, destination, last transfer) from the list of known peers.
- **Window gate.** slt serve refuses to start unless the desktop window is running (exit code 3); --no-ui skips it explicitly and the skip is recorded in the event log.
- **Failures leave a trace.** A failed transfer records the reason in both the status file and the peer registry, so "why did it fail last time" is answerable without rerunning.

## Assets

| File | SHA-256 |
|---|---|
| securelink-1.1.1-macos-arm64.tar.gz | 871ad8c8d0612d008a7ce4538014c10e52b05c5a0f29ef8edb2fd84110586ab7 |
| securelink-1.1.1-winx64.tar.gz | 412ef8626d45a8d803f2aa6c1c4eb9bca4e2d4ae901766a9e87860b00ad01754 |

Both archives are framework-dependent (the .NET 10 runtime must be installed). Unpack a directory, run slt ui to open the status window, then slt serve to receive.
