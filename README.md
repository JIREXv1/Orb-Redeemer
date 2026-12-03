# Discord / Phoenix Orb Redeemer

> [!WARNING]
> **Using this program directly violates Discord’s Terms of Service because it automates actions on Discord.** Like self-bots and modified Discord clients, its use carries a risk of account restrictions, suspension, or permanent termination. Orb purchases are irreversible, and Discord may change or remove the “500 Orbs for 1-Day” offer at any time. You are solely responsible for choosing to use this program and for any consequences to your account.

**The released EXE is compiled and published by GitHub Actions directly from the source in this repository; it is not a separately uploaded replacement build.**

A readable Windows utility that automates Discord's visible **1-Day Nitro Credit** checkout through Windows UI Automation. It supports the official Discord desktop client and Discord Phoenix. PTB and Canary are detected but untested.

## Download

Download `Discord-Orb-Redeemer.exe` from the latest GitHub Release. On first launch it creates only `logs.log` beside the EXE.

## Before running

- Use Windows 10 or Windows 11.
- Set Discord or Phoenix to English.
- Send the supplied 500-Orb redemption URL in a DM, then paste that DM message link into the app.
- Keep the selected Discord client running. Choose the intended process when multiple supported clients are open.
- Read the in-app instructions before enabling real redemption.

The default mode is a dry run. Real redemption must be enabled in Options and confirmed again before it can spend Orbs. The app reads the Orb balance twice before claiming and will not cross the configured reserve. A reserve of `0` permits the last affordable 500-Orb claim.

## How it works

The app locates Discord controls using Windows UI Automation accessibility data. It does not use screenshots, OCR, fixed coordinates, Discord tokens, private APIs, process injection, or message sending.

Important activity is shown in the app and written to `logs.log`. The log excludes Discord profile names, usernames, user IDs, DM message links, and tokens. If you encounter unexpected behavior, send the log to [JIREX](https://discord.com/users/635038874497843211) with a description of what happened.

Administrator access is normally unnecessary. If Discord was launched as administrator, restart it normally or run the redeemer at the same integrity level.

## Source

The program is plain C# with no obfuscator or packer. GitHub Actions builds the release directly from `OrbRedeemer.cs`, runs its built-in self-test, and places only the EXE in the Releases tab. The release description contains its SHA-256 hash.

## License

Released into the public domain under the [Unlicense](LICENSE).
