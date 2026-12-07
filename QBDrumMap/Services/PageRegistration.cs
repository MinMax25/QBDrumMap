using libQBAvalonia.Attributes;

namespace QBDrumMap.Services;

public sealed record PageRegistration(Type ViewModelType, Type ViewType, PageCacheMode CacheMode);
