#include "TANInvoluteGear.h"
struct ShTag {using type=void(CInvoluteGearTAN::*)();friend type member(ShTag);};
template<class T,typename T::type M> struct Access {friend typename T::type member(T){return M;}};
template struct Access<ShTag,&CInvoluteGearTAN::Calf_sh>;
extern "C" void CallEq60(CInvoluteGearTAN* g){(g->*member(ShTag{}))();}
