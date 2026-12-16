#include "TANRVReducer.h"
#include <cmath>
#include <algorithm>
extern CRVReducerTAN gRVReducer;
extern "C" void CallContact(CInvoluteGearTAN*);
// Controlled exterior contact geometry. Base pitch is 1 mm; r determines
// the distance from pitch point C to the active pinion tip in base pitches.
extern "C" __declspec(dllexport) void ContactFactors(double z1,double z2,double ea,double eb,double beta,double r,int quality,double* out){
 auto& g=gRVReducer.mFirstGearPair;const double at=.3490658503988659;
 const double db1=z1/Pi,db2=z2/Pi,c1=db1/2*std::tan(at),c2=db2/2*std::tan(at);
 const double tip1=c1+r,tip2=c2+ea-r;
 g.mPinion.Z=int(z1);g.mGear.Z=int(z2);g.mGear.IOMeshIndex=1;
 g.mPinion.db=db1;g.mGear.db=db2;
 g.mPinion.d_Na=2*std::hypot(db1/2,tip1);g.mGear.d_Na=2*std::hypot(db2/2,tip2);
 g.alpha_wt=at;g.Xi_alpha=ea;g.Xi_beta=eb;g.beta=beta;g.HelixModificationQuality=quality;
 CallContact(&g);
 const double v[]={g.Z_B,g.Z_D,g.mPinion.d_Na,g.mGear.d_Na,db1,db2,at,c1,c2,tip1,tip2};
 std::copy(v,v+11,out);
}
extern "C" __declspec(dllexport) void ContactSnapshot(double* out){
 auto& g=gRVReducer.mFirstGearPair;
 const double v[]={double(g.mPinion.Z),double(g.mGear.Z),g.mn,g.beta,g.alpha_t,g.alpha_wt,g.beta_b,g.a_w,g.b,
 g.mPinion.d,g.mGear.d,g.mPinion.db,g.mGear.db,g.mPinion.d_Fa,g.mGear.d_Fa,g.mPinion.d_Ff,g.mGear.d_Ff,
 g.mPinion.d_Na,g.mGear.d_Na,g.mPinion.d_Nf,g.mGear.d_Nf,g.Xi_alpha,g.Xi_beta,g.g_alpha,g.Z_B,g.Z_D,
 g.Z_H,g.Z_E,g.Z_Xi,g.Z_beta,g.F_t,g.K_A,g.K_gama,g.K_v,g.K_Hbeta,g.K_Halpha,g.sigma_H0,g.mPinion.sigma_H,g.mGear.sigma_H,
 g.mPinion.Ex,g.mGear.Ex,g.mPinion.Prxy,g.mGear.Prxy,double(g.HelixModificationQuality)};
 std::copy(v,v+44,out);
}
extern "C" void CallGeometry(CInvoluteGearTAN*);
// db1/db2, usable tip1/tip2, form root1/root2, line-of-action span.
extern "C" __declspec(dllexport) void ActiveInterval(const double* p,double* out){
 auto& g=gRVReducer.mFirstGearPair;g.mGear.IOMeshIndex=1;
 g.mPinion.db=p[0];g.mGear.db=p[1];g.mPinion.d_Fa=p[2];g.mGear.d_Fa=p[3];g.mPinion.d_Ff=p[4];g.mGear.d_Ff=p[5];
 g.alpha_wt=.3490658503988659;g.a_w=p[6]/std::sin(g.alpha_wt);g.pet=20;g.b=100;g.beta=0;g.mn=8;
 CallGeometry(&g);
 const double v[]={g.mPinion.d_Na,g.mGear.d_Na,g.mPinion.d_Nf,g.mGear.d_Nf,g.g_alpha,g.Xi_alpha,g.Xi_beta,g.Xi_Gama};
 std::copy(v,v+8,out);
}
