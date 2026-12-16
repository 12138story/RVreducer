#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#define private public
#include "TANInvoluteGear.h"
#undef private
extern "C" void CallEq60(CInvoluteGearTAN*);
// Controlled existing Calf_sh expression, no new product API.
extern "C" __declspec(dllexport) void Eq60Probe(const double* p,double* out){
 CInvoluteGearTAN g;g.GearPairType=int(p[0]);g.n_P=int(p[1]);g.AssembleType=int(p[2]);g.IsShaftStiffening=int(p[3]);
 g.b=p[4];g.mPinion.d=p[5];g.d_sh=p[6];g.PinionMeanPointToSpanMeanPointDistance=p[7];g.BearingSpanLength=p[8];g.F_m=p[9];
 CallEq60(&g);out[0]=g.f_sh;out[1]=g.k_p;
}
