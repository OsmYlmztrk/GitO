// Copyright (c) 2026 Osman Yılmaztürk. MIT License.

#include "GitBlueprintMergeCommandlet.h"


#include "MergeSession.h"
#include "BlueprintMergeApply.h"
#include "Engine/Blueprint.h"
#include "Misc/FileHelper.h"
#include "Serialization/JsonReader.h"


#include UE_INLINE_GENERATED_CPP_BY_NAME(GitBlueprintMergeCommandlet)

DEFINE_LOG_CATEGORY_STATIC(LogGitBlueprintMergeCommandlet, Log, All);

namespace
{
	using namespace GitBlueprintMerge;

	// Read tokens directly: a JSON object map silently overwrites duplicate decisions.
	bool ReadChoices(const FString& Params, const FMergePlan& Plan, TMap<int32, EResolution>& Choices)
	{
		FString Prefer, ChoicesFile;
		const bool bPrefer = FParse::Value(*Params, TEXT("Prefer="), Prefer);
		const bool bFile = FParse::Value(*Params, TEXT("Choices="), ChoicesFile);
		if (bPrefer)
		{
			const EResolution Side = ParseSide(Prefer);
			if (bFile || Side == EResolution::Unchanged)
				return false;
			for (int32 Group = 0; Group < Plan.NumGroups; ++Group)
				Choices.Add(Group, Side);
			return true;
		}
		if (!bFile)
			return true;

		FString Json;
		if (!FFileHelper::LoadFileToString(Json, *ChoicesFile))
			return false;

		const auto Reader = TJsonReaderFactory<>::Create(Json);
		EJsonNotation Token;
		if (!Reader->ReadNext(Token) || Token != EJsonNotation::ObjectStart)
			return false;
		while (Reader->ReadNext(Token))
		{
			if (Token == EJsonNotation::ObjectEnd)
				return !Reader->ReadNext(Token) && Reader->GetErrorMessage().IsEmpty();
			if (Token != EJsonNotation::String)
				return false;

			const FString& Key = Reader->GetIdentifier();
			int32 Group = 0;
			if (Key.IsEmpty() || Key.Len() > 10 || (Key.Len() > 1 && Key[0] == '0'))
				return false;
			for (TCHAR Digit : Key)
			{
				if (Digit < '0' || Digit > '9' || Group > (MAX_int32 - (Digit - '0')) / 10)
					return false;
				Group = Group * 10 + (Digit - '0');
			}
			const EResolution Side = ParseSide(Reader->GetValueAsString());
			if (Group >= Plan.NumGroups || Choices.Contains(Group) || Side == EResolution::Unchanged)
				return false;
			Choices.Add(Group, Side);
		}
		return false;
	}
}

UGitBlueprintMergeCommandlet::UGitBlueprintMergeCommandlet()
{
	IsClient = false;
	IsServer = false;
	IsEditor = true;
	LogToConsole = true;
	ShowErrorCount = false;
}

int32 UGitBlueprintMergeCommandlet::Main(const FString& Params)
{
	using namespace GitBlueprintMerge;
	FString Candidate, ExpectedAsset;
	if (FParse::Value(*Params, TEXT("Validate="), Candidate))
	{
		if (!FParse::Value(*Params, TEXT("ExpectedAsset="), ExpectedAsset) || ExpectedAsset.IsEmpty())
			return 2;

		FRevision Revision;
		bool bValid = LoadRevision(Candidate, TEXT("Validate"), Revision);
		if (bValid && !Revision.Asset->GetName().Equals(ExpectedAsset, ESearchCase::IgnoreCase))
		{
			UE_LOG(LogGitBlueprintMergeCommandlet, Error, TEXT("Expected %s but reopened %s."), *ExpectedAsset, *Revision.Asset->GetName());
			bValid = false;
		}
		if (bValid && Revision.Blueprint)
		{
			TArray<FString> Problems;
			bValid = CompileMerged(Revision.Blueprint, Problems);
			for (const FString& Problem : Problems)
				UE_LOG(LogGitBlueprintMergeCommandlet, Error, TEXT("%s"), *Problem);
		}
		ReleaseRevision(Revision);
		return bValid ? 0 : 4;
	}

	FString BaseFile, OursFile, TheirsFile, ReportFile, OutputFile, PackageName;
	FParse::Value(*Params, TEXT("Base="), BaseFile);
	FParse::Value(*Params, TEXT("Ours="), OursFile);
	FParse::Value(*Params, TEXT("Theirs="), TheirsFile);
	FParse::Value(*Params, TEXT("Report="), ReportFile);
	FParse::Value(*Params, TEXT("Output="), OutputFile);
	FParse::Value(*Params, TEXT("PackageName="), PackageName);

	if (BaseFile.IsEmpty() || OursFile.IsEmpty() || TheirsFile.IsEmpty())
	{
		UE_LOG(LogGitBlueprintMergeCommandlet, Error, TEXT("Usage: -run=GitBlueprintMerge -Base=<file> -Ours=<file> -Theirs=<file> [-Report=<json>] ")
			TEXT("[-Output=<file> [-PackageName=<name>] [-Choices=<json> | -Prefer=ours|theirs] [-LeaveOutUnsupported]]"));
		return 2;
	}

	FMergeSession Session;
	if (!Session.Load(BaseFile, OursFile, TheirsFile))
		return 2;

	Session.LogPlan();

	// Write the merged result when asked and every conflict has a decision.
	TMap<int32, EResolution> Choices;
	if (!ReadChoices(Params, Session.GetPlan(), Choices))
	{
		UE_LOG(LogGitBlueprintMergeCommandlet, Error, TEXT("Invalid merge decisions. Use either -Prefer or a readable -Choices JSON object with unique, in-range group numbers and valid sides."));
		return 2;
	}
	const bool bDecided = Session.GetPlan().NumConflicts == 0 || Choices.Num() == Session.GetPlan().NumGroups;
	if (!OutputFile.IsEmpty() && bDecided)
		Session.Merge(Choices, OutputFile, PackageName, FParse::Param(*Params, TEXT("LeaveOutUnsupported")));

	if (!ReportFile.IsEmpty() && !Session.WriteReport(ReportFile))
		return 4;

	if (Session.WasWritten())
		return 0;
	return Session.GetPlan().NumConflicts > 0 && !bDecided ? 1 : (OutputFile.IsEmpty() ? 0 : 3);
}
