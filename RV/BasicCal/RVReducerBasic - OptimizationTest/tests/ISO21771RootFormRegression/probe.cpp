#include "TANRVReducer.h"
extern CRVReducerTAN gRVReducer;
#include <cmath>
// p: mn,beta,alpha_n,z,haP0,rhoP0,xE,cutter,angle,z0,a0,dFa0,db0,alpha_wt0.
extern "C" __declspec(dllexport) double RootForm(const double* p){
 CInvoluteGearTAN::CSingleInvoluteTAN g;
 g.s_pr=0;g.mn=p[0];g.beta=p[1];g.alpha_n=p[2];g.Z=int(p[3]);g.h_aP0=p[4];g.rho_aP0=p[5];
 g.Cutter=int(p[7]);g.Angle=int(p[8]);g.z0=p[9];g.a0=p[10];g.d_Fa0=p[11];g.d_b0=p[12];g.alpha_wt0=p[13];
 g.d=std::abs(g.Z)*g.mn/std::cos(g.beta);g.alpha_t=std::atan(std::tan(g.alpha_n)/std::cos(g.beta));g.db=g.d*std::cos(g.alpha_t);g.IOMeshIndex=g.Z>0?1:-1;
 return g.CalGearParad_Ff(p[6]);
}

// Verify an isolated manufacturing comparison preserves nominal global state.
extern "C" __declspec(dllexport) void RootPairSnapshot(double* out){
 auto& p=gRVReducer.mFirstGearPair;
 const double values[]={p.mPinion.d_Ff,p.mGear.d_Ff,p.mPinion.d_Fa,p.mGear.d_Fa,
 p.mPinion.d_Nf,p.mGear.d_Nf,p.mPinion.d_Na,p.mGear.d_Na,p.g_alpha,p.Xi_alpha};
 for(int i=0;i<10;++i)out[i]=values[i];
}
