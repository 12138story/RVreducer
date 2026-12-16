#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#include <cstring>
#define private public
#include "TANInvoluteGear.h"
#undef private

extern "C" void ZWAuditCall(CInvoluteGearTAN*);

// Test-only observer for the existing CInvoluteGearTAN::CalZW() routing.
// p[0] = pinion MaterialType, p[1] = gear MaterialType,
// p[2] = pinion CaseHardness (HRC, integer-valued in 40..60 for this audit),
// p[3] = gear CaseHardness (HRC, integer-valued in 40..60 for this audit),
// p[4] = u, p[5] = Rho_red, p[6] = pinion R_zH, p[7] = gear R_zH,
// p[8] = v_40, p[9] = Velocity.
// out[0] = pinion Z_W, out[1] = gear Z_W,
// out[2] = pinion Z_WStatic, out[3] = gear Z_WStatic,
// out[4] = member u after CalZW (must remain the controlled input value).
extern "C" __declspec(dllexport) void ZWControlled(const double* p, double* out)
{
	CInvoluteGearTAN g;
	g.mPinion.MaterialType = static_cast<int>(p[0]);
	g.mGear.MaterialType = static_cast<int>(p[1]);
	g.mPinion.CaseHardness = static_cast<int>(p[2]);
	g.mGear.CaseHardness = static_cast<int>(p[3]);
	g.u = p[4];
	g.Rho_red = p[5];
	g.mPinion.R_zH = p[6];
	g.mGear.R_zH = p[7];
	g.v_40 = p[8];
	g.Velocity = p[9];
	ZWAuditCall(&g);
	out[0] = g.mPinion.Z_W;
	out[1] = g.mGear.Z_W;
	out[2] = g.mPinion.Z_WStatic;
	out[3] = g.mGear.Z_WStatic;
	out[4] = g.u;
}
