// The reference's first load of the mods' user options: Mod::loadAll's recommended and fixed passes and the validation after them
// (Mod.cpp, inserted verbatim by tools/capture-user-options-reference.ps1) over the reference's registration functions (Options.cpp)
// and variables (Options.inc.h), with an OptionInfo whose load is OptionInfo.cpp's. The platform is desktop Windows: _WIN32 is
// defined by the compiler and __MOBILE__, __MORPHOS__, DINGOO and __APPLE__ are not.
#include <cstdio>
#include <sstream>
#include <string>
#include <map>
#include <algorithm>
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
class OptionInfo {
    OptionType _type; std::string _id, _cat; void *_ref; std::string _def;
public:
    OptionInfo(OptionOwner, const std::string &id, bool *r, bool def, const std::string & = "", const std::string &cat = "") : _type(OPTION_BOOL), _id(id), _cat(cat), _ref(r), _def(def ? "true" : "false") { *r = def; }
    OptionInfo(OptionOwner, const std::string &id, int *r, int def, const std::string & = "", const std::string &cat = "") : _type(OPTION_INT), _id(id), _cat(cat), _ref(r), _def(std::to_string(def)) { *r = def; }
    OptionInfo(OptionOwner, const std::string &id, SDLKey *r, SDLKey def, const std::string & = "", const std::string &cat = "") : _type(OPTION_KEY), _id(id), _cat(cat), _ref(r), _def(std::to_string((int)def)) { *r = def; }
    OptionInfo(OptionOwner, const std::string &id, std::string *r, const char *def, const std::string & = "", const std::string &cat = "") : _type(OPTION_STRING), _id(id), _cat(cat), _ref(r), _def(def) { *r = def; }
    OptionType type() const { return _type; }
    const std::string &id() const { return _id; }
    const std::string &category() const { return _cat; }
    // OptionInfo::load(map, makeLowercase), OptionInfo.cpp:124-160, with the references untyped
    void load(const std::map<std::string, std::string> &map, bool makeLowercase) const
    {
        std::string id = _id;
        if (makeLowercase) std::transform(id.begin(), id.end(), id.begin(), ::tolower);
        auto it = map.find(id);
        if (it != map.end())
        {
            std::string value = it->second;
            std::stringstream ss;
            bool b = false;
            int i;
            switch (_type)
            {
            case OPTION_BOOL: ss << std::boolalpha << value; ss >> std::boolalpha >> b; *(bool *)_ref = b; break;
            case OPTION_INT: ss << std::dec << value; ss >> std::dec >> i; *(int *)_ref = i; break;
            case OPTION_KEY: ss << std::dec << value; ss >> std::dec >> i; *(SDLKey *)_ref = (SDLKey)i; break;
            case OPTION_STRING: *(std::string *)_ref = value; break;
            }
        }
    }
    std::string text() const
    {
        switch (_type)
        {
        case OPTION_BOOL: return *(bool *)_ref ? "true" : "false";
        case OPTION_INT: return std::to_string(*(int *)_ref);
        case OPTION_KEY: return std::to_string((int)*(SDLKey *)_ref);
        default: return *(std::string *)_ref;
        }
    }
    const std::string &def() const { return _def; }
};
namespace SavedGame { const int MAX_EQUIPMENT_LAYOUT_TEMPLATES = 50; } /* SavedGame.h:119 */
namespace Options {
#define OPT
// OPTIONS_INC
#undef OPT
std::vector<OptionInfo> _info;
int saves = 0;
const std::vector<OptionInfo> &getOptionInfo() { return _info; }
void save() { ++saves; }
// CREATE_FUNCTIONS
void create()
{
    _info.clear(); // as Options::create does
    createOptionsOXC(); createAdvancedOptionsOXC(); createControlsOXC();
    createOptionsOXCE(); createAdvancedOptionsOXCE(); createControlsOXCE();
    createOptionsOTHER(); createAdvancedOptionsOTHER(); createControlsOTHER();
}
}
typedef std::map<std::string, std::string> Map;
// Mod::loadAll's passes (Mod.cpp, the part between the recommended options and the end of the validation)
struct ModPasses
{
    Map _recommendedUserOptions, _fixedUserOptions;
    void run()
    {
// MOD_PASSES
    }
};
struct Scenario { const char *name; bool wereSet; Map recommended, fixed; };
static std::string quote(const std::string &s)
{
    std::string r = "\"";
    for (char c : s) { if (c == '"' || c == 92) r += (char)92; r += c; }
    return r + "\"";
}
}
int main()
{
    using namespace OpenXcom;
    const std::vector<Scenario> scenarios = {
        {"recommended-first-load", false,
            {{"allowPsionicCapture", "true"}, {"strafe", " true yes"}, {"battleAutoEnd", "True"}, {"autosaveFrequency", "3x"}, {"oxceModValidationLevel", "7"},
             {"maximizeInfoScreens", "true"}, {"oxceRecommendedOptionsWereSet", "true"}, {"displayWidth", "800"}, {"keyBattleLeft", "5"}, {"notAnOption", "1"},
             {"oxceMaxEquipmentLayoutTemplates", "25"}}, {}},
        {"recommended-flag-set", true, {{"allowPsionicCapture", "true"}, {"autosaveFrequency", "3"}}, {}},
        {"recommended-sets-the-four", false,
            {{"oxceLinks", "true"}, {"oxceUpdateCheck", "true"}, {"oxceAutoNightVisionThreshold", "9"}, {"oxceAlternateCraftEquipmentManagement", "true"}}, {}},
        {"fixed-drops-the-six", true,
            {}, {{"oxceLinks", "true"}, {"oxceUpdateCheck", "true"}, {"maximizeInfoScreens", "true"}, {"oxceModValidationLevel", "7"}, {"oxceAutoNightVisionThreshold", "9"},
                 {"oxceAlternateCraftEquipmentManagement", "true"}, {"strafe", "true"}, {"autosaveFrequency", "-4"}}},
        {"fixed-over-recommended", false, {{"strafe", "true"}, {"autosaveFrequency", "3"}}, {{"strafe", "false"}, {"battleAutoEnd", "true"}}},
        {"fixed-with-the-flag-set", true, {{"autosaveFrequency", "3"}}, {{"autosaveFrequency", "8"}}},
        {"layout-templates-validated", true, {}, {{"oxceMaxEquipmentLayoutTemplates", "35"}}},
        {"layout-templates-kept", true, {}, {{"oxceMaxEquipmentLayoutTemplates", "30"}}},
    };
    std::printf("[\n");
    for (size_t s = 0; s < scenarios.size(); ++s) {
        Options::create();
        Options::saves = 0;
        Options::oxceRecommendedOptionsWereSet = scenarios[s].wereSet;
        ModPasses mod;
        mod._recommendedUserOptions = scenarios[s].recommended;
        mod._fixedUserOptions = scenarios[s].fixed;
        mod.run();
        std::printf("  {\"scenario\":%s,\"saves\":%d,\"changed\":{", quote(scenarios[s].name).c_str(), Options::saves);
        bool first = true;
        for (const auto &info : Options::getOptionInfo()) {
            if (info.text() == info.def()) continue;
            std::printf("%s%s:%s", first ? "" : ",", quote(info.id()).c_str(), quote(info.text()).c_str());
            first = false;
        }
        std::printf("}}%s\n", s + 1 < scenarios.size() ? "," : "");
    }
    std::printf("]\n");
}
