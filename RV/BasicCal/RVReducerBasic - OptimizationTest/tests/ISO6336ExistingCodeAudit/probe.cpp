#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#include <cstring>
#define private public
#include "TANInvoluteGear.h"
#undef private
#include <cmath>
// Observations of existing functions only. No production API or algorithm added.
// p: mn, beta, overlap, rim ratio, mesh sign, quality, virtual contact ratio.
extern "C" __declspec(dllexport) void ExistingBendingFactors(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN g;
 g.mn=p[0];g.beta=p[1];g.IOMeshIndex=int(p[4]);g.ToleranceClass=int(p[5]);
 g.h=2.25*g.mn;g.df=100*g.mn;
 const double rim=p[3]*(g.IOMeshIndex>0?g.h:g.mn);
 g.D_i=g.df+(g.IOMeshIndex>0?-2:2)*rim;
 g.Get_Ybeta(p[2]);g.Get_YB();g.Get_YDT(p[6]);
 out[0]=g.Y_beta;out[1]=g.Y_B;out[2]=g.Y_DT;out[3]=g.s_R;out[4]=g.Iss_RTooSmall;
}
#include "TANRVReducer.h"
extern CRVReducerTAN gRVReducer;
// Caller initializes the real public input mapping before this observation.
// p: quality1, quality2, modification1, modification2, virtual contact ratio.
extern "C" __declspec(dllexport) void ExistingDeepPair(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 g.mPinion.ToleranceClass=int(p[0]);g.mGear.ToleranceClass=int(p[1]);
 g.mPinion.IsProfileModification=int(p[2]);g.mGear.IsProfileModification=int(p[3]);
 g.Xi_alpha=p[4]*pow(cos(g.beta_b),2);
 g.CalToothBendingStrength();
 out[0]=g.mPinion.Y_DT;out[1]=g.mGear.Y_DT;
 out[2]=g.mPinion.ToleranceClass;out[3]=g.mGear.ToleranceClass;
}
// p: material, cycles, module, RaF. Output finite factors only, not complete stress.
extern "C" __declspec(dllexport) void ExistingLifeSizeSurface(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN g;
 g.MaterialType=int(p[0]);g.N_L=p[1];g.mn=p[2];g.R_aF=p[3];
 g.Get_YNT();g.Get_YX();g.Get_YRrefT();
 out[0]=g.Y_NT;out[1]=g.Y_NTStatic;out[2]=g.Y_X;out[3]=g.Y_XStatic;
 out[4]=g.Y_RrefT;out[5]=g.Y_RrefTStatic;
}
// p: material, sigmaS, sigma02, sigmaB, qs, YS, Smin, cycles.
extern "C" __declspec(dllexport) void ExistingNotchSafety(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN g;
 g.MaterialType=int(p[0]);g.sigma_s=p[1];g.sigma_02=p[2];g.sigma_B=p[3];
 g.q_s=p[4];g.Y_S=p[5];g.S_Fmin=p[6];g.N_L=p[7];
 g.mn=5;g.R_aF=10.0/6;g.sigma_Flim=400;g.sigma_F=200;
 g.CalSafetyCoef();
 out[0]=g.Y_deltarelT;out[1]=g.Y_deltarelTStatic;
 out[2]=g.sigma_FP;out[3]=g.sigma_FPStatic;out[4]=g.S_F;out[5]=g.S_FStatic;
}
// p: pair sigmaHlim, viscosity40, viscosity50 (-9999 selects v40), speed.
// Initialized public geometry is retained; only the existing factor call is observed.
extern "C" __declspec(dllexport) void ExistingLubricantFactors(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 const double savedV50=g.v_50;
 g.mPinion.sigma_Hlim=g.mGear.sigma_Hlim=p[0];
 g.v_40=p[1];g.v_50=p[2];g.Velocity=p[3];g.CalSurfaceDurability();
 out[0]=g.Z_L;out[1]=g.Z_v;out[2]=g.Z_R;
 out[3]=g.Z_LStatic;out[4]=g.Z_vStatic;out[5]=g.Z_RStatic;
 g.v_50=savedV50;
}
extern "C" __declspec(dllexport) void ExistingObservedLubricant(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 out[0]=g.sigma_Hlim;out[1]=g.v_40;out[2]=g.v_50;out[3]=g.Velocity;
 out[4]=g.Z_L;out[5]=g.Z_v;out[6]=g.Z_R;
}
// Observe actual work-hardening assignments after the public stress calculation.
extern "C" __declspec(dllexport) void ExistingObservedWorkHardening(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 out[0]=g.mPinion.Z_W;out[1]=g.mGear.Z_W;
 out[2]=g.mPinion.Z_WStatic;out[3]=g.mGear.Z_WStatic;
 out[4]=g.Rho_red;out[5]=g.Velocity;out[6]=g.v_40;
 out[7]=g.mPinion.R_zH;out[8]=g.mGear.R_zH;
 out[9]=g.mPinion.CaseHardness;out[10]=g.mGear.CaseHardness;
 out[11]=g.mPinion.sigma_HPStatic;out[12]=g.mGear.sigma_HPStatic;
}
// Observe stiffness and coupled load-factor values after the real public entry.
// Internal strength outputs are diagnostic only; no internal bending acceptance.
extern "C" __declspec(dllexport) void ExistingObservedStiffness(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 out[0]=g.mPinion.zn;out[1]=g.mGear.zn;out[2]=g.q_p;out[3]=g.c_thp;
 out[4]=g.c_p;out[5]=g.c_gamaalpha;out[6]=g.c_gama_beta;
 out[7]=g.C_M;out[8]=g.C_R;out[9]=g.C_B;out[10]=g.beta;
 out[11]=g.Xi_alpha;out[12]=g.K_A;out[13]=g.K_gama;out[14]=g.F_t;out[15]=g.b;
 out[16]=g.mPinion.x;out[17]=g.mGear.x;out[18]=g.K_v;out[19]=g.K_Hbeta;out[20]=g.K_Fbeta;
 out[21]=g.K_Halpha;out[22]=g.K_Falpha;out[23]=g.mPinion.q_s;out[24]=g.mGear.q_s;
}
// Controlled algebra check: keep initialized geometry, vary only existing x inputs
// to the existing stiffness call. Not a physical shifted-gear strength case.
extern "C" __declspec(dllexport) void ExistingStiffnessShift(const double* shifts){
 auto& g=gRVReducer.mFirstGearPair;g.mPinion.x=shifts[0];g.mGear.x=shifts[1];g.CalBasicFactors();
}
// p: material, sigmaS=sigma02, sigmaB, qs, YS, Smin, cycles, mn, RzF.
// Controls existing factor inputs only; not a complete gear geometry fixture.
extern "C" __declspec(dllexport) void ExistingFiniteLifeBending(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN g;
 g.MaterialType=int(p[0]);g.sigma_s=g.sigma_02=p[1];g.sigma_B=p[2];g.q_s=p[3];g.Y_S=p[4];
 g.S_Fmin=p[5];g.N_L=p[6];g.mn=p[7];g.R_aF=p[8]/6.0;g.sigma_Flim=400;g.sigma_F=200;
 g.CalSafetyCoef();
 out[0]=g.sigma_FP;out[1]=g.sigma_FPStatic;out[2]=g.S_F;out[3]=g.S_FStatic;
 out[4]=g.Y_NT;out[5]=g.Y_NTStatic;out[6]=g.Y_deltarelT;out[7]=g.Y_deltarelTStatic;
 out[8]=g.Y_RrefT;out[9]=g.Y_RrefTStatic;out[10]=g.Y_X;out[11]=g.Y_XStatic;
}
extern "C" __declspec(dllexport) void ExistingObservedBendingLife(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 for(int i=0;i<2;++i){auto& s=*g.mGearPtrList[i];double* v=out+12*i;
  v[0]=s.N_L;v[1]=s.sigma_Flim;v[2]=s.S_Fmin;v[3]=s.Y_deltarelT;v[4]=s.Y_deltarelTStatic;
  v[5]=s.Y_RrefT;v[6]=s.Y_X;v[7]=s.Y_NT;v[8]=s.Y_NTStatic;v[9]=s.sigma_FPStatic;v[10]=s.S_F;v[11]=s.S_FStatic;
 }
}
// p: material, pitting allowed, requested cycles. Exact Get_Z_NT observation.
extern "C" __declspec(dllexport) void ExistingContactLifeFactor(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN s;s.MaterialType=int(p[0]);s.LimitedPittingAllowable=int(p[1]);
 s.n=1000;s.Lh=p[2]/60000;s.Get_Z_NT();out[0]=s.N_L;out[1]=s.Z_NT;out[2]=s.Z_NTStatic;
}
// p: material (same partners), pitting, cycles (same partners), SHmin, v40, RaH.
// Existing public geometry/forces are initialized before this controlled factor call.
// Same-material partners deliberately avoid the deferred HRC/HB work-hardening path.
extern "C" __declspec(dllexport) void ExistingControlledContactLife(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 g.S_Hmin=p[3];g.v_40=p[4];g.mPinion.MaterialType=g.mGear.MaterialType=int(p[0]);
 for(int j=0;j<2;++j){auto& s=*g.mGearPtrList[j];s.LimitedPittingAllowable=int(p[1]);s.Lh=p[2]/(60*s.n);s.R_zH=6*p[5];}
 g.CalSurfaceDurability();
 out[0]=g.Z_L;out[1]=g.Z_v;out[2]=g.Z_R;out[3]=g.Rho_red;out[4]=g.Velocity;
 for(int j=0;j<2;++j){auto& s=*g.mGearPtrList[j];double* v=out+5+12*j;
  v[0]=s.N_L;v[1]=s.Z_NT;v[2]=s.Z_NTStatic;v[3]=s.Z_W;v[4]=s.Z_WStatic;
  v[5]=s.sigma_HP;v[6]=s.sigma_HPStatic;v[7]=s.S_H;v[8]=s.S_HStatic;v[9]=s.sigma_H;v[10]=s.sigma_Hlim;v[11]=g.S_Hmin;
 }
}
extern "C" __declspec(dllexport) void ExistingObservedContactLife(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 out[0]=g.Z_L;out[1]=g.Z_v;out[2]=g.Z_R;out[3]=g.S_Hmin;
 for(int j=0;j<2;++j){auto& s=*g.mGearPtrList[j];double* v=out+4+11*j;
  v[0]=s.N_L;v[1]=s.Z_NT;v[2]=s.Z_NTStatic;v[3]=s.Z_W;v[4]=s.Z_WStatic;v[5]=s.sigma_Hlim;
  v[6]=s.sigma_HP;v[7]=s.sigma_HPStatic;v[8]=s.S_H;v[9]=s.S_HStatic;v[10]=s.sigma_H;
 }
}
