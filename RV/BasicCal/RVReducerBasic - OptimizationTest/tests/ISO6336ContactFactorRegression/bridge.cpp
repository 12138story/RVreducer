#include "TANRVReducer.h"
struct ContactMember {using type=void(CInvoluteGearTAN::*)();friend type member(ContactMember);};
template<ContactMember::type M> struct Access {friend ContactMember::type member(ContactMember){return M;}};
template struct Access<&CInvoluteGearTAN::CalZBAndZD>;
extern "C" void CallContact(CInvoluteGearTAN* g){(g->*member(ContactMember{}))();}
struct GeometryMember {using type=void(CInvoluteGearTAN::*)();friend type geometryMember(GeometryMember);};
template<GeometryMember::type M> struct GeometryAccess {friend GeometryMember::type geometryMember(GeometryMember){return M;}};
template struct GeometryAccess<&CInvoluteGearTAN::CalContactPathLengthZJ>;
extern "C" void CallGeometry(CInvoluteGearTAN* g){(g->*geometryMember(GeometryMember{}))();}
