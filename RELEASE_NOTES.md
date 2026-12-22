# What's changed

<!-- Update this list together with user-visible changes under src/. -->

- **Follow the Windows default device.** The lists for **Normal mic** and
  **Monitoring** start with a **Windows default** entry. Choose it and MicMixer
  uses the device Windows uses, also when you switch it in Windows while
  routing is on. A specific device is still the choice that never moves.
- **The level rings show quiet sound.** The rings in the overlay and the stream
  overlay now reach down to −60 dBFS instead of −42, so music at a low volume
  moves the ring instead of leaving it empty. The colors mean the same levels
  as before.