#include "TANRVReducer.h"
struct BetaMember {using type=void(CInvoluteGearTAN::*)();friend type member(BetaMember);};
struct AlphaMember {using type=void(CInvoluteGearTAN::*)();friend type member(AlphaMember);};
template<class Tag,typename Tag::type M> struct Access {friend typename Tag::type member(Tag){return M;}};
template struct Access<BetaMember,&CInvoluteGearTAN::CalFaceLoadFactorsKHbetaKFbeta>;
template struct Access<AlphaMember,&CInvoluteGearTAN::CalFaceLoadFactorsKHalphaKFalpha>;
extern "C" void CallBeta(CInvoluteGearTAN* g){(g->*member(BetaMember{}))();}
extern "C" void CallAlpha(CInvoluteGearTAN* g){(g->*member(AlphaMember{}))();}
struct BasicMember {using type=void(CInvoluteGearTAN::*)();friend type member(BasicMember);};
struct RatioMember {using type=void(CInvoluteGearTAN::*)();friend type member(RatioMember);};
template struct Access<BasicMember,&CInvoluteGearTAN::CalBasicFactors>;
template struct Access<RatioMember,&CInvoluteGearTAN::CalZXi>;
extern "C" void CallBasic(CInvoluteGearTAN* g){(g->*member(BasicMember{}))();}
extern "C" void CallRatio(CInvoluteGearTAN* g){(g->*member(RatioMember{}))();}
