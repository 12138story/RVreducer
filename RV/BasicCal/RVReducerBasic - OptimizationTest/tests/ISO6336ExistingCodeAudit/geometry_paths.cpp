#include <vector>
#include <string>
#include <cmath>
#include <algorithm>
#include <cstring>
#define private public
#include "TANRVReducer.h"
#undef private
extern CRVReducerTAN gRVReducer;
// Actual ordinary geometry, isolated from the public ZJ pipeline.
// p: z1,z2,mn,alpha,beta,aw,width,x1,x2; xE=x for zero thinning.
extern "C" __declspec(dllexport) void ExistingLegacyGeometry(const double* p,double* out){
 CInvoluteGearTAN g;
 double a[]={p[0],1,p[6],1,p[7],.25,.38,0,0,0,p[7],2,0,0};
 double b[]={p[1],-1,p[6],1,p[8],.25,.38,0,0,0,p[8],2,0,0};
 double c[]={p[2],p[3],p[4],p[5],1,1};
 g.DefineGearPairGeometry(a,b,c);g.CalGearPairGeometry();
 const double values[]={g.mPinion.d,g.mGear.d,g.mPinion.db,g.mGear.db,g.mPinion.da,g.mGear.da,g.mPinion.df,g.mGear.df,g.alpha_wt,g.g_alpha,g.Xi_alpha,g.Xi_beta,g.mPinion.d_Ff,g.mGear.d_Ff,g.mPinion.d_Nf,g.mGear.d_Nf,g.mPinion.d_Na,g.mGear.d_Na};
 std::copy(values,values+18,out);
}
// Observations only; the real public entry has completed before this call.
extern "C" __declspec(dllexport) void ExistingGeometryTrace(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 const double pair[]={g.Xi_alpha,g.Xi_beta,g.Xi_Gama,g.K_v,g.K_Hbeta,g.K_Fbeta,g.K_Halpha,g.K_Falpha,g.Z_R,g.Rho_red,g.sigma_H0,g.mPinion.rho_y,g.mGear.rho_y};
 std::copy(pair,pair+13,out);
 for(int j=0;j<2;++j){auto& s=*g.mGearPtrList[j];double* v=out+13+29*j;
 const double values[]={s.zn,s.mn,s.GG,s.HH,s.theta,s.d_n,s.d_bn,s.d_an,s.d_en,s.alpha_en,s.gama_e,s.alpha_Fen,s.s_Fn,s.rho_F,s.h_Fe,s.q_s,s.Y_F,s.Y_S,s.Y_beta,s.Y_B,s.Y_DT,s.sigma_F0,s.sigma_F,s.sigma_FP,s.S_F,s.d_y,s.db,s.m_x,s.p_z};
 std::copy(values,values+29,v);}
}


// Existing formula only. p: root normal chord sFn, root radius rhoF, moment arm hFe.
// Synthetic fields isolate applicability boundaries; not complete gear designs.
extern "C" __declspec(dllexport) void ExistingYSRange(const double* p,double* out){
 CInvoluteGearTAN::CSingleInvoluteTAN s;
 s.s_Fn=p[0];s.rho_F=p[1];s.h_Fe=p[2];s.Get_YS();
 out[0]=s.q_s;out[1]=s.Y_S;
}

extern "C" double AuditLegacyCallback(double*,void**,int);
// Compare the existing callback (ordinary geometry then ZJ) with direct ZJ.
// Caller resets real public initialization before each mode. p: x1,xsum,mode.
extern "C" __declspec(dllexport) void ExistingOptimizationCallback(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;
 g.x_Sum=p[1];double x=p[0];void* obj[]={&g};
 if(p[2]==0) out[0]=AuditLegacyCallback(&x,obj,0);
 else if(p[2]==1) out[0]=AuditLegacyCallback(&x,obj,1);
 else {g.mPinion.x=x;g.mGear.x=p[1]-x;g.InterfaceCalGeometryAndStrength();out[0]=p[2]==2?g.mPinion.S_F-g.mGear.S_F:g.mPinion.S_H-g.mGear.S_H;}
 const double values[]={g.mPinion.x,g.mGear.x,g.g_alpha,g.Xi_alpha,g.K_v,g.K_Hbeta,g.K_Fbeta,g.K_Halpha,g.K_Falpha,g.mPinion.sigma_H,g.mGear.sigma_H,g.mPinion.sigma_F,g.mGear.sigma_F,g.mPinion.S_F,g.mGear.S_F,g.mPinion.S_H,g.mGear.S_H,g.mPinion.X_E,g.mGear.X_E,g.mPinion.d_Ff,g.mGear.d_Ff};
 std::copy(values,values+21,out+1);
}

// Conditional ordinary-path interval probe; bypass cutter generation only.
// p: db1,db2,dFa1,dFa2,dFf1,dFf2,span. External only.
extern "C" __declspec(dllexport) void ExistingLegacyInterval(const double* p,double* out){
 CInvoluteGearTAN g;g.mGear.IOMeshIndex=1;
 g.mPinion.db=p[0];g.mGear.db=p[1];g.mPinion.d_Fa=p[2];g.mGear.d_Fa=p[3];
 g.mPinion.d_Ff=p[4];g.mGear.d_Ff=p[5];
 g.alpha_wt=Pi/6;g.a_w=2*p[6];g.pet=1;g.mn=1;g.b=10;g.beta=0;
 g.CalContactPathLength();
 const double v[]={g.g_alpha,g.Xi_alpha,g.Xi_beta,g.Xi_Gama,g.mPinion.d_Nf,g.mGear.d_Nf,g.mPinion.d_Na,g.mGear.d_Na};
 std::copy(v,v+8,out);
}

// Existing width/load observations after public initialization.
extern "C" __declspec(dllexport) void ExistingWidthLoad(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 double v[]={g.mn,g.b,g.F_t,g.K_A*g.K_gama*g.K_v*g.K_Fbeta*g.K_Falpha};
 std::copy(v,v+4,out);
 for(int j=0;j<2;++j){auto& a=*g.mGearPtrList[j];double v[]={a.b_Design,a.b_eff,a.Y_F,a.Y_S,a.Y_beta,a.Y_B,a.Y_DT,a.sigma_F0,a.sigma_F};std::copy(v,v+9,out+4+9*j);}
}
// p: T,n,torque-index,rpm-index,driving gear,mesh sign (controlled load only). Observes existing load entry.
extern "C" __declspec(dllexport) void ExistingLoadFlags(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;g.mGear.Z=int(p[5])*abs(g.mGear.Z);g.mGear.IOMeshIndex=int(p[5]);g.DrivingGear=int(p[4]);g.CalGearTransmissionRatio();
 g.DefineLoadPara(p[0],p[1],1000,p[2]!=0,p[3]!=0);g.mPinion.CalForce();g.mGear.CalForce();
 double v[]={g.mPinion.Z*1.,g.mGear.Z*1.,g.mPinion.d,g.mGear.d,g.mPinion.N_m*1.,g.mGear.N_m*1.,g.i};std::copy(v,v+7,out);
 for(int j=0;j<2;++j){auto& a=*g.mGearPtrList[j];double v[]={a.T,a.n,a.TorqueDirect*1.,a.F_t,a.F_r,a.F_a,a.F_n,a.SpiralIndex*1.,a.alpha_n,a.beta};std::copy(v,v+10,out+7+10*j);}
}
extern "C" __declspec(dllexport) void ExistingStateSnapshot(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 for(int j=0;j<2;++j){auto& a=*g.mGearPtrList[j];double v[]={a.Z*1.,a.x,a.d,a.mSingleData.d_a,a.mSingleData.d_Ff,a.mESingleData.d_a,a.mISingleData.d_a};std::copy(v,v+7,out+7*j);}
}

// Passive NC-05 observation after the real public stress call; no alternate formula.
extern "C" __declspec(dllexport) void ExistingFaceLoadTrace(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 const double v[]={g.F_m,g.b,g.F_t,g.K_A,g.K_gama,g.K_v,g.c_gama_beta,g.f_sh,g.f_ma,g.F_beta_y,g.K_Hbeta,g.K_Fbeta,g.mPinion.d,g.Velocity,g.mPinion.f_Hbeta,g.mGear.f_Hbeta,double(g.mPinion.MaterialType),double(g.mGear.MaterialType),g.mPinion.sigma_Hlim,g.mGear.sigma_Hlim,g.mPinion.b_Design/g.mPinion.h,g.mGear.b_Design/g.mGear.h,double(g.mPinion.HelixModificationType),double(g.mPinion.IsFavorableContactPostion)};
 std::copy(v,v+24,out);
}
