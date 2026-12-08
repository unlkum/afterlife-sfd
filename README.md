# afterlife-sfd

Post-death duels and bot practice for Superfighters Deluxe while the main round continues.

The script builds small sealed rooms outside the selected Versus map. Dead players opt in;
a solo player gets a trainer bot, and a second player replaces the bot.

| Command | Action |
| --- | --- |
| `/afterlife` | Enter after death |
| `/watch` | Return to spectating |
| `/quiet` | Toggle your script messages |
| `/guide` | Show help |
| `/testlife` | Host: enter a controlled bot test |
| `/resume` | Host: resume main-round bots after the test |
| `/fists`, `/pipe`, `/katana` | Choose your training weapon |

**[Установка и тест на русском](README.ru.md)**

Windows: download the repository ZIP, extract it, run `INSTALL.cmd`.
Host yourself + three independent bots, type `/startscript Afterlife`, start a **new round**,
then type `/testlife`. No custom arena map needs downloading.

First test release. Logic tests pass; actual game compilation, physics and two-client camera
behavior still need an in-game check. See [VALIDATION.md](VALIDATION.md).
The first version selects Individual camera before the round starts; it does not switch cameras
when another player dies. Maps with camera triggers and custom victory logic are unsupported.
