#include "TANRVReducer.h"
// Explicit template instantiation permits naming a private member without
// changing the product declaration or its MSVC access-qualified linkage.
struct DynamicMember {
    using type = void (CInvoluteGearTAN::*)();
    friend type dynamicMember(DynamicMember);
};
template <DynamicMember::type Member> struct DynamicAccess {
    friend DynamicMember::type dynamicMember(DynamicMember) { return Member; }
};
template struct DynamicAccess<&CInvoluteGearTAN::CalDynamicFactorKV>;
extern "C" void AuditCalDynamic(CInvoluteGearTAN* gear) {
    (gear->*dynamicMember(DynamicMember{}))();
}
