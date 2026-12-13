// The reference's user option catalog (Options.cpp, the nine create* functions) and its variable declarations
// (Options.inc.h), inserted verbatim by tools/capture-user-options-reference.ps1 over a stub OptionInfo that records
// what the constructor receives. The platform is desktop Windows: _WIN32 is defined by the compiler and __MOBILE__,
// __MORPHOS__, DINGOO and __APPLE__ are not.
#include <cstdio>
#include <string>
#include <vector>
#include "SDL_keysym.h"
#define MIX_MAX_VOLUME 128 /* SDL_mixer.h:99 */
#define SDL_BUTTON_LEFT 1 /* SDL_mouse.h:123 */
#define SDL_BUTTON_MIDDLE 2 /* SDL_mouse.h:124 */
typedef enum { SDL_GRAB_QUERY = -1, SDL_GRAB_OFF = 0, SDL_GRAB_ON = 1, SDL_GRAB_FULLSCREEN } SDL_GrabMode; /* SDL_video.h:925 */
namespace OpenXcom {
struct Screen { static const int ORIGINAL_WIDTH = 320; static const int ORIGINAL_HEIGHT = 200; }; /* Screen.cpp:42 */
enum SeverityLevel { LOG_FATAL, LOG_ERROR, LOG_WARNING, LOG_INFO, LOG_DEBUG, LOG_VERBOSE, LOG_UNCENSORED }; /* Logger.h:31-40 */
// ENUMS
enum OptionType { OPTION_BOOL, OPTION_INT, OPTION_STRING, OPTION_KEY };
enum OptionOwner { OPTION_OXC, OPTION_OXCE, OPTION_OTHER, OPTION_OWNER_MAX };
enum TextWrapping { WRAP_AUTO, WRAP_LETTERS, WRAP_WORDS };
struct Row { OptionOwner owner; std::string id, desc, cat; OptionType type; std::string def; };
std::vector<Row> rows;
struct OptionInfo {
    OptionInfo(OptionOwner owner, const std::string &id, bool *, bool def, const std::string &desc = "", const std::string &cat = "") { rows.push_back({owner, id, desc, cat, OPTION_BOOL, def ? "true" : "false"}); }
    OptionInfo(OptionOwner owner, const std::string &id, int *, int def, const std::string &desc = "", const std::string &cat = "") { rows.push_back({owner, id, desc, cat, OPTION_INT, std::to_string(def)}); }
    OptionInfo(OptionOwner owner, const std::string &id, SDLKey *, SDLKey def, const std::string &desc = "", const std::string &cat = "") { rows.push_back({owner, id, desc, cat, OPTION_KEY, std::to_string((int)def)}); }
    OptionInfo(OptionOwner owner, const std::string &id, std::string *, const char *def, const std::string &desc = "", const std::string &cat = "") { rows.push_back({owner, id, desc, cat, OPTION_STRING, def}); }
};
namespace Options {
#define OPT
// OPTIONS_INC
#undef OPT
std::vector<OptionInfo> _info;
// CREATE_FUNCTIONS
void create()
{
    createOptionsOXC(); createAdvancedOptionsOXC(); createControlsOXC();
    createOptionsOXCE(); createAdvancedOptionsOXCE(); createControlsOXCE();
    createOptionsOTHER(); createAdvancedOptionsOTHER(); createControlsOTHER();
}
}
static std::string quote(const std::string &s)
{
    std::string r = "\"";
    for (char c : s) { if (c == '"' || c == 92) r += (char)92; r += c; }
    return r + "\"";
}
}
int main()
{
    OpenXcom::Options::create();
    const char *owners[] = {"OXC", "OXCE", "OTHER"};
    const char *types[] = {"bool", "int", "string", "key"};
    std::printf("[\n");
    for (size_t i = 0; i < OpenXcom::rows.size(); ++i) {
        const auto &r = OpenXcom::rows[i];
        std::printf("  {\"owner\":\"%s\",\"id\":%s,\"type\":\"%s\",\"default\":%s,\"category\":%s,\"description\":%s}%s\n",
            owners[r.owner], OpenXcom::quote(r.id).c_str(), types[r.type], OpenXcom::quote(r.def).c_str(),
            OpenXcom::quote(r.cat).c_str(), OpenXcom::quote(r.desc).c_str(), i + 1 < OpenXcom::rows.size() ? "," : "");
    }
    std::printf("]\n");
}
