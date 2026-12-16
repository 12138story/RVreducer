#include "TANInvoluteGear.h"
struct BendTag {using type=double(*)(double*,void**);friend type get(BendTag);};
struct ContactTag {using type=double(*)(double*,void**);friend type get(ContactTag);};
template<class Tag,typename Tag::type Fn>struct Access {friend typename Tag::type get(Tag){return Fn;}};
template struct Access<BendTag,&CInvoluteGearTAN::AuxiliaryFunctionForOptimizeProfileShiftByBending>;
template struct Access<ContactTag,&CInvoluteGearTAN::AuxiliaryFunctionForOptimizeProfileShiftByContact>;
extern "C" double AuditLegacyCallback(double* x,void** obj,int mode){return mode==0?get(BendTag{})(x,obj):get(ContactTag{})(x,obj);}
