#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#include <cstring>
#define private public
#include "TANRVReducer.h"
#undef private
extern CRVReducerTAN gRVReducer;
extern "C" void AuditCalDynamic(CInvoluteGearTAN*);

// Observation-only exports; compile unchanged product classes and initialize through
// the real CalInvGearStress2 mapping before each isolated Method B calculation.
extern "C" __declspec(dllexport) double RunningIn(int material, double limit, double deviation, double speed)
{
    CInvoluteGearTAN::CSingleInvoluteTAN gear;
    gear.MaterialType = material;
    gear.sigma_Hlim = limit;
    return gear.Get_y_alpha(deviation, speed);
}
extern "C" __declspec(dllexport) void MethodB(const double* p, double* out)
{
    auto& g = gRVReducer.mFirstGearPair;
    // p: N, contact ratio, material1/2, sigmaHlim1/2, fpb, ffa,
    // KA, Kgamma, nominal line load Ft/b, Ca1/2, Cf1/2, quality1/2, modified1/2.
    g.Xi_Gama=p[1];
    g.mPinion.MaterialType=int(p[2]); g.mGear.MaterialType=int(p[3]);
    g.mPinion.sigma_Hlim=p[4]; g.mGear.sigma_Hlim=p[5];
    g.mPinion.f_pb=g.mGear.f_pb=p[6];
    g.mPinion.f_falpha=g.mGear.f_falpha=p[7];
    g.K_A=p[8]; g.K_gama=p[9]; g.F_t=p[10]*g.b;
    g.mPinion.C_a=p[11]; g.mGear.C_a=p[12];
    g.mPinion.C_f=p[13]; g.mGear.C_f=p[14];
    g.C_a=(p[11]+p[12])/2;
    g.mPinion.ToleranceClass=int(p[15]); g.mGear.ToleranceClass=int(p[16]);
    g.mPinion.IsProfileModification=int(p[17]);g.mGear.IsProfileModification=int(p[18]);
    g.mPinion.CalEquivalentMass();g.mGear.CalEquivalentMass();
    const double reduced=g.mPinion.EquivalentMass*g.mGear.EquivalentMass/(g.mPinion.EquivalentMass+g.mGear.EquivalentMass);
    const double resonance=30000.0/Pi/g.mPinion.Z*std::sqrt(g.c_gamaalpha/reduced);
    g.mPinion.n=p[0]*resonance;
    AuditCalDynamic(&g);
    const double values[]={g.K_v,g.N,g.N_S,g.Velocity,g.c_p,g.y_p,g.y_f,g.Bp,g.Bf,g.Bk,g.Cv1,g.Cv2,g.Cv3,g.Cv4,g.Cv5,g.Cv6,g.Cv7,g.n_E1};
    std::copy(values,values+18,out);
}
extern "C" __declspec(dllexport) void ObservedMaterial(double* out)
{
    auto& g=gRVReducer.mFirstGearPair;
    double values[]={double(g.mPinion.MaterialType),double(g.mGear.MaterialType),g.mPinion.sigma_Hlim,g.mGear.sigma_Hlim,g.mPinion.Ex,g.mGear.Ex,g.mPinion.Density,g.mGear.Density};
    std::copy(values,values+8,out);
}
extern "C" __declspec(dllexport) void ObservedStiffness(double* out)
{
    auto& g=gRVReducer.mFirstGearPair;
    double values[]={g.c_p,g.c_gamaalpha,g.c_gama_beta,g.F_t,g.b,g.Xi_alpha,g.beta,g.mPinion.zn,g.mGear.zn};
    std::copy(values,values+9,out);
}
