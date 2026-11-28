# Security policy

## Supported versions

Only the newest release gets fixes. SpiderNotch updates itself, so please make
sure you're on the latest version (spider menu → *Check for Updates…*).

## Reporting a problem

Please **don't** open a public issue for security problems. Instead use
GitHub's private reporting:
[Report a vulnerability](https://github.com/ymmhzrtp7d-tech/SpiderNotch/security/advisories/new).

You'll get a reply within a week. Once it's fixed, the release notes credit
you (unless you'd rather not).

## The optional fan helper

Manual fan control uses a small root helper (launchd daemon), installed only
if the user chooses it. It listens on a local Unix socket, answers only the
user who installed it, accepts only a few fixed commands (`FanProtocol.Request`),
and can write only fan keys to the SMC (`SMCFan.allowedToWrite`). It restores
automatic fan control on start, stop, missing heartbeats and high temperatures.

## How updates are protected

- Every update archive is signed with an **EdDSA (ed25519) key**. The public
  half is built into the app (`SUPublicEDKey`); Sparkle refuses any download
  whose signature doesn't match, even if GitHub or the network were compromised.
- The private key is never in this repository. It lives in the maintainer's
  Keychain and in an encrypted GitHub Actions secret.
- When a Developer ID certificate is configured, releases are also signed by
  Apple's code signing and notarized by Apple.
