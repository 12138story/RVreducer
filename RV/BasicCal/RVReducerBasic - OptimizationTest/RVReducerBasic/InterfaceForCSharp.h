#pragma once
#include "TANRVReducer.h"
CRVReducerTAN gRVReducer;
struct InvGearObjInC
{
    double* GeometryData;
    double* MateriaData;
    double* AppData;
    double* TolerenceData;
    double* LoadData;
    double* AssembleData;
    double* LocData;
};
extern "C" __declspec(dllexport) void CalTotalTorqueAndRPM(double* Indata, double* OutData);
extern "C" __declspec(dllexport) void CalInvGearTolerence(double* Indata, double* OutData);
//extern "C" __declspec(dllexport) void CalInvGearStress(double* InGeometrydata, double* InMaterialAndManufactureData, double* InAppData, double* InTolerenceData, double* InLoadData, double* InAssembleData, double* InLocData,double* OutData);
extern "C" __declspec(dllexport) void CalInvGearStress2(int* InDivideIndex, double* InInputData, double* OutData);
// Two per-gear masks after CalInvGearStress2: 1 tolerances, 2 rack undercut,
// 4 invalid nominal root, 8 invalid limit root, 16 reversed allowances, 32 shortened active tip, 64 root relief.
extern "C" __declspec(dllexport) void GetInvGearGeometryStatus(int* OutStatus);
// Independent tooth-thickness/tip-diameter upper/lower corners, external rack
// model only. 16 rows of 14 doubles: xE1,xE2,dFa1,dFa2,dFf1,dFf2,
// dNf1,dNf2,dNa1,dNa2,gAlpha,epsilonAlpha,alphaWt,aw. 16 status integers:
// 0 valid geometry only, 1 invalid/empty, 2 unsupported process, 4 reversed bounds.
// Nominal global result is not modified. No strength/envelope maximum is asserted.
extern "C" __declspec(dllexport) void CalInvGearManufacturingCorners(
    int* InDivideIndex, double* InInputData, double* OutData, int* OutStatus);
//extern "C" __declspec(dllexport) void CalInvGearStress2(InvGearObjInC* InObj, double* OutData);
//extern "C" __declspec(dllexport) void CalCycloidGearStress(double* InputData, double* OutputData);
extern "C" __declspec(dllexport) void CalCycloidGearStressByObj(int* InputIndexDividIndex,double* InputData, double* OutputData);
//曲轴计算
//extern "C" __declspec(dllexport) void CalCrankShaftSystem(int* InputIntIndexDividIndex, int* InputDoubleIndexDividIndex, int* InputIntData, double* InputDoubleData,double* OutputData);
extern "C" __declspec(dllexport) void CalCrankShaftSystem2(int* InputIntIndexDividIndex, int* InputIntData, double* InputDoubleData, double* OutputData);
extern "C" __declspec(dllexport) void Testfunc();
extern "C" __declspec(dllexport) void CalGeometry(double* Indata, double* OutData);
extern "C" __declspec(dllexport) void RecommondPara(double* Indata, double* OutData);
extern "C" __declspec(dllexport) void GetForceAndForceLocation(int* CoordinateNumber, double* OutputDataX, double* OutputDataY);
extern "C" __declspec(dllexport) int RecommondBearingLife(double* Indata, double* OutData, char** OutCodes, int maxCount, int maxLen);
extern "C" __declspec(dllexport) void RecommondShaftPara(int* InputIntIndexDividIndex, int* InputIntData, double* InputDoubleData, double* OutputData, double* OutData);
extern "C" __declspec(dllexport) void CalBearingLife(double* Indata, double* OutData);
extern "C" __declspec(dllexport) void RecommondMainBearing(double* Indata, double* OutData);
extern "C" __declspec(dllexport) int CalCustomBearingLife(double* InData, double* OutData);
void ConvertInputDataToRVSetTotalObj(double* Indata, CRVReducerTAN& OutObj);
void ConvertInputDataToCycloidObj(double* InputData, CPinionCycloidGearTAN& OutObj);
void ConvertInputDataToCycloidObj(int* InputIndexDividIndex,double* InputData, CPinionCycloidGearTAN& OutObj);
void ConvertInputDataToInvObj(int* InputIndexDividIndex, double* InputData, CInvoluteGearTAN& OutObj);
void ConvertInputDataToShaftObj(int* InputIntIndexDividIndex,int* InputDoubleIndexDividIndex,int* InputIntData, double* InputDoubleData, CShaftTAN& OutObj);
void ConvertInputDataToShaftObj(int* InputIntData, double* InputDoubleData, CShaftTAN& OutObj);
void ConvertInputDataToBearingObj(int InLocationParaStartIndex, double* InputDoubleData, CBearingTAN& OutObj);
void AssemblyGearAndMainBearing(CShaftSystemTAN& TestShaftSystem, double* Indata, double* InBearingData, double* OutData);
namespace NSTanExportSpace
{

	void ExportInvGearDataToOutputDataList(CInvoluteGearTAN::CSingleInvoluteTAN& InGear, double* OutData);
}