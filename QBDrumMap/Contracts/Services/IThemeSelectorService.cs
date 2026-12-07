using libQBAvalonia.Enums;

namespace QBDrumMap.Contracts.Services;

public interface IThemeSelectorService
{
    void SetTheme(BaseTheme theme, string colorname);
}
