#include "TANInvoluteGear.h"
struct ZWTag { using type=void(CInvoluteGearTAN::*)(); friend type get(ZWTag); };
template<class T,typename T::type F> struct AccessZW { friend typename T::type get(T){return F;} };
template struct AccessZW<ZWTag,&CInvoluteGearTAN::CalZW>;
extern "C" void ZWAuditCall(CInvoluteGearTAN* p){(p->*get(ZWTag{}))();}
