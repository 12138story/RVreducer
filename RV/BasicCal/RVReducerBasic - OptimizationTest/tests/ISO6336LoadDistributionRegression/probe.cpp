#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#define private public
#include "TANRVReducer.h"
#undef private
extern CRVReducerTAN gRVReducer;
extern "C" void CallBeta(CInvoluteGearTAN*);
extern "C" void CallAlpha(CInvoluteGearTAN*);
extern "C" __declspec(dllexport) void BetaAllowance(int type,double limit,double deviation,double speed,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN g;g.MaterialType=type;g.sigma_Hlim=limit;
 out[0]=g.Get_y_beta(type,deviation,speed);out[1]=g.get_x_beta(type);
}
// p: type1,type2,limit1,limit2,speed,fHbeta1,fHbeta2,helixType,
// favourable,lineLoad(Ft/b),width1,height1,width2,height2,KA,Kgamma,Kv.
extern "C" __declspec(dllexport) void BetaFactors(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 g.mPinion.MaterialType=int(p[0]);g.mGear.MaterialType=int(p[1]);
 g.mPinion.sigma_Hlim=p[2];g.mGear.sigma_Hlim=p[3];g.Velocity=p[4];
 g.mPinion.f_Hbeta=p[5];g.mGear.f_Hbeta=p[6];g.mPinion.HelixModificationType=int(p[7]);g.mPinion.IsFavorableContactPostion=int(p[8]);
 g.F_t=p[9]*g.b;g.mPinion.b_Design=p[10];g.mPinion.h=p[11];g.mGear.b_Design=p[12];g.mGear.h=p[13];
 g.K_A=p[14];g.K_gama=p[15];g.K_v=p[16];
 CallBeta(&g);
 const double values[]={g.K_Hbeta,g.K_Fbeta,g.F_beta_y,g.f_sh,g.f_ma,g.F_m,g.c_gama_beta,g.b,g.mPinion.d,g.d_sh,g.k_p,g.PinionMeanPointToSpanMeanPointDistance,g.BearingSpanLength,double(g.n_P)};
 std::copy(values,values+14,out);
}
// p: eg,ea,Ze,fpb,ffa,speed,type1,type2,limit1,limit2,modified,
// lineLoad(Ft/b),KA,Kgamma,Kv,KHbeta,cgammaalpha.
extern "C" __declspec(dllexport) void AlphaFactors(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 g.Xi_Gama=p[0];g.Xi_alpha=p[1];g.Z_epsilon=p[2];g.f_pb=p[3];g.f_falpha=p[4];g.Velocity=p[5];
 g.mPinion.MaterialType=int(p[6]);g.mGear.MaterialType=int(p[7]);g.mPinion.sigma_Hlim=p[8];g.mGear.sigma_Hlim=p[9];g.mPinion.IsProfileModification=int(p[10]);
 g.F_t=p[11]*g.b;g.K_A=p[12];g.K_gama=p[13];g.K_v=p[14];g.K_Hbeta=p[15];g.c_gamaalpha=p[16];
 CallAlpha(&g);out[0]=g.K_Halpha;out[1]=g.K_Falpha;out[2]=g.F_tH/g.b;
}
extern "C" __declspec(dllexport) void DistributionSnapshot(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 const double v[]={g.K_Hbeta,g.K_Fbeta,g.F_beta_y,g.f_sh,g.f_ma,g.F_m,g.c_gama_beta,g.b,g.mPinion.d,g.d_sh,g.k_p,g.PinionMeanPointToSpanMeanPointDistance,g.BearingSpanLength,double(g.n_P),g.mPinion.b_Design,g.mPinion.h,g.mGear.b_Design,g.mGear.h,g.Velocity,g.K_Halpha,g.K_Falpha,g.F_tH/g.b,g.f_pb,g.f_falpha,g.c_gamaalpha,g.Xi_Gama,g.Xi_alpha,g.Z_epsilon};
 std::copy(v,v+28,out);
}
