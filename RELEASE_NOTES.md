# What's changed

<!-- Update this list together with user-visible changes under src/. -->

- **MicMixer starts again.** Version 2026.12.1 closed right away when you
  started it. If you have that version, download the installer and run it over
  the existing installation. Your settings are kept.
- **Follow the Windows default device.** The lists for **Normal mic** and
  **Monitoring** start with a **Windows default** entry. Choose it and MicMixer
  uses the device Windows uses, also when you switch it in Windows while
  routing is on. A specific device is still the choice that never moves.
- **MicMixer voices sound cleaner.** The two starter voices are less rough,
  most of all on a low voice; in exchange they add 20 ms more delay (60 ms
  instead of 40). **Create a voice** now starts on the
  **Time-domain** pitch engine, which has the least delay. Choose **Signalsmith**
  when you want to adjust resonance separately from pitch. Voices you have
  already saved keep their settings.
- **The level rings show quiet sound.** The rings in the overlay and the stream
  overlay now reach down to −60 dBFS instead of −42, so music at a low volume
  moves the ring instead of leaving it empty. The colors mean the same levels
  as before.
- **Downloads keep up with the sites.** MicMixer now uses yt-dlp 2026.12.12. It is
  fetched the next time you download something. The download panel shows
  progress again and tells you when MP3 conversion starts.
