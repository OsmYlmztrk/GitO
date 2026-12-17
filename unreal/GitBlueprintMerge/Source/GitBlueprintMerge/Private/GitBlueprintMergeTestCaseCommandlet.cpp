// Copyright (c) 2026 Osman Yılmaztürk. MIT License.

#include "GitBlueprintMergeTestCaseCommandlet.h"

#include "Blueprint/WidgetTree.h"
#include "Components/Button.h"
#include "Components/CanvasPanel.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Components/TextBlock.h"
#include "Factories/Factory.h"
#include "DataTableEditorUtils.h"
#include "EdGraph/EdGraph.h"
#include "EdGraph/EdGraphNode.h"
#include "EdGraph/EdGraphPin.h"
#include "EdGraphSchema_K2.h"
#include "Engine/Blueprint.h"
#include "Engine/BlueprintGeneratedClass.h"
#include "Engine/DataTable.h"
#include "Engine/PreviewMeshCollection.h"
#include "Engine/PrimaryAssetLabel.h"
#include "Engine/SCS_Node.h"
#include "Engine/SimpleConstructionScript.h"
#include "K2Node_CallFunction.h"
#include "K2Node_Event.h"
#include "K2Node_FunctionEntry.h"
#include "Kismet/KismetSystemLibrary.h"
#include "Materials/Material.h"
#include "Materials/MaterialInstanceConstant.h"
#include "Kismet2/BlueprintEditorUtils.h"
#include "Kismet2/KismetEditorUtilities.h"
#include "BlueprintMergeApply.h"
#include "ScopedTransaction.h"
#include "LevelMerge.h"
#include "MergeSession.h"
#include "Misc/Paths.h"
#include "GameFramework/Actor.h"
#include "HAL/FileManager.h"
#include "Misc/PackageName.h"
#include "Misc/PackagePath.h"
#include "UObject/LinkerInstancingContext.h"
#include "UObject/Package.h"
#include "UObject/UObjectHash.h"
#include "UObject/SavePackage.h"
#include "WorldPartition/DataLayer/DataLayerAsset.h"

#include UE_INLINE_GENERATED_CPP_BY_NAME(GitBlueprintMergeTestCaseCommandlet)

DEFINE_LOG_CATEGORY_STATIC(LogGitBlueprintMergeTestCase, Log, All);

namespace
{
	/** First node with this title (spaces ignored), optionally with a pin holding the given default value. */
	UEdGraphNode* FindNode(const UBlueprint* Blueprint, const TCHAR* Title, const TCHAR* PinName = nullptr, const TCHAR* PinValue = nullptr)
	{
		const FString Wanted = FString(Title).Replace(TEXT(" "), TEXT(""));

		TArray<UEdGraph*> Graphs;
		Blueprint->GetAllGraphs(Graphs);
		for (const UEdGraph* Graph : Graphs)
		{
			for (UEdGraphNode* Node : Graph->Nodes)
			{
				if (!Node || Node->GetNodeTitle(ENodeTitleType::ListView).ToString().Replace(TEXT(" "), TEXT("")) != Wanted)
					continue;

				const UEdGraphPin* Pin = PinName ? Node->FindPin(FName(PinName)) : nullptr;
				if (!PinName || (Pin && Pin->DefaultValue == PinValue))
					return Node;
			}
		}

		UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Node '%s' not found."), Title);
		return nullptr;
	}

	/** Sets a property of Container (an object or a row of Struct) from text. */
	void SetText(const UStruct* Struct, void* Container, UObject* Owner, const TCHAR* Name, const TCHAR* Value)
	{
		const FProperty* Property = FindFProperty<FProperty>(Struct, FName(Name));
		if (!Property || !Property->ImportText_InContainer(Value, Container, Owner, PPF_None))
			UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Could not set '%s' to '%s'."), Name, Value);
	}

	void SetText(UObject* Object, const TCHAR* Name, const TCHAR* Value)
	{
		SetText(Object->GetClass(), Object, Object, Name, Value);
	}

	void SetRow(UDataTable* Table, const TCHAR* Row, const TCHAR* Field, const TCHAR* Value)
	{
		uint8* Memory = Table->FindRowUnchecked(FName(Row));
		if (!Memory)
			Memory = FDataTableEditorUtils::AddRow(Table, FName(Row));
		SetText(Table->GetRowStruct(), Memory, Table, Field, Value);
	}

	/** Editable properties of an actor and its components as text, keyed actor/<prop> and comp/<component>/<prop>. */
	TMap<FString, FString> ActorFacts(AActor* Actor, const FString& TempLevel, const FString& Level, const FString& TempPackage)
	{
		TMap<FString, FString> Facts;
		auto Add = [&](const FString& Prefix, UObject* Object)
		{
			UObject* Defaults = Object->GetClass()->GetDefaultObject();
			for (TFieldIterator<FProperty> It(Object->GetClass()); It; ++It)
			{
				if (!It->HasAnyPropertyFlags(CPF_Edit) || It->HasAnyPropertyFlags(CPF_Transient))
					continue;
				FString Value;
				It->ExportText_InContainer(0, Value, Object, Defaults, Object, PPF_None);
				Value.ReplaceInline(*TempLevel, *Level);
				Value.ReplaceInline(*TempPackage, TEXT("<self>"));
				Facts.Add(Prefix + It->GetName(), Value);
			}
		};

		Add(TEXT("actor/"), Actor);
		for (UActorComponent* Component : Actor->GetComponents())
			Add(FString::Printf(TEXT("comp/%s/"), *Component->GetName()), Component);
		return Facts;
	}

	/**
	 * -ActorLoadCheck -Level=/Game/Map -Base= -Ours= -Theirs=: spike for level merges. Loads three revisions of one
	 * external actor package side by side; each gets its own transient world, and an instancing context maps the
	 * level package the actor imports (its outer PersistentLevel) to that world. Logs the facts that differ.
	 */
	int32 ActorLoadCheck(const FString& Level, const FString& BaseFile, const FString& OursFile, const FString& TheirsFile)
	{
		const FString LevelName = FPackageName::GetShortName(Level);
		const TCHAR* Labels[] = {TEXT("Base"), TEXT("Ours"), TEXT("Theirs")};
		const FString Files[] = {BaseFile, OursFile, TheirsFile};
		TMap<FString, FString> Facts[3];

		for (int32 Index = 0; Index < 3; ++Index)
		{
			const FString Guid = FGuid::NewGuid().ToString();
			const FString TempLevel = FString::Printf(TEXT("/Temp/GBMLevel_%s_%s/%s"), Labels[Index], *Guid, *LevelName);
			UPackage* WorldPackage = CreatePackage(*TempLevel);
			WorldPackage->SetFlags(RF_Transient);
			UWorld* World = UWorld::CreateWorld(EWorldType::Inactive, false, FName(*LevelName), WorldPackage, false, ERHIFeatureLevel::Num, nullptr, true);

			const FString TempFile = FPaths::Combine(FPaths::DiffDir(), FString::Printf(TEXT("GBMActor_%s_%s"), Labels[Index], *Guid)) + FPackageName::GetAssetPackageExtension();
			if (IFileManager::Get().Copy(*TempFile, *Files[Index]) != COPY_OK)
			{
				UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("ACTOR %s: could not copy %s"), Labels[Index], *Files[Index]);
				return 2;
			}

			FLinkerInstancingContext Context;
			Context.AddPackageMapping(FName(*Level), FName(*TempLevel));
			UPackage* Package = LoadPackage(nullptr, FPackagePath::FromLocalPath(TempFile), LOAD_None, nullptr, &Context);

			AActor* Actor = nullptr;
			if (Package)
			{
				ForEachObjectWithPackage(Package, [&Actor](UObject* Object)
				{
					Actor = Cast<AActor>(Object);
					return Actor == nullptr;
				}, EGetObjectsFlags::None);
			}

			if (!Actor)
			{
				UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("ACTOR %s: no actor loaded (package %s)"), Labels[Index], Package ? *Package->GetName() : TEXT("null"));
				return 2;
			}

			UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("ACTOR %s: %s (%s) outer=%s world=%s components=%d"), Labels[Index], *Actor->GetActorLabel(),
				*Actor->GetClass()->GetName(), *Actor->GetOuter()->GetPathName(), *World->GetPathName(), Actor->GetComponents().Num());
			Facts[Index] = ActorFacts(Actor, TempLevel, Level, Package->GetName());
		}

		TSet<FString> Keys;
		for (const TMap<FString, FString>& Map : Facts)
		{
			for (const TPair<FString, FString>& Pair : Map)
				Keys.Add(Pair.Key);
		}

		int32 Differences = 0;
		for (const FString& Key : Keys)
		{
			const FString* Base = Facts[0].Find(Key);
			const FString* Ours = Facts[1].Find(Key);
			const FString* Theirs = Facts[2].Find(Key);
			auto Text = [](const FString* Value) { return Value ? *Value : FString(TEXT("<none>")); };
			if (Text(Base) != Text(Ours) || Text(Base) != Text(Theirs))
			{
				++Differences;
				UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("DIFF %s | base=%s | ours=%s | theirs=%s"), *Key, *Text(Base), *Text(Ours), *Text(Theirs));
			}
		}

		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("ACTOR facts: %d, differing: %d"), Facts[1].Num(), Differences);
		return 0;
	}

	/**
	 * -LevelMergeCheck -Manifest=<json> [-Choose=ours|theirs|level] [-Report=<json>]: runs the level merge session
	 * without its window. Logs every actor and change; with -Choose it decides everything that way and saves.
	 */
	int32 LevelMergeCheck(const FString& ManifestFile, const FString& Choose, const FString& ReportFile)
	{
		using namespace GitBlueprintMerge;

		FLevelMergeSession Session;
		if (!Session.Load(ManifestFile, Choose.IsEmpty() && !ReportFile.IsEmpty()))
			return 2;

		TArray<FLevelActor>& Actors = Session.GetActors();
		for (int32 ActorIndex = 0; ActorIndex < Actors.Num(); ++ActorIndex)
		{
			const FLevelActor& Actor = Actors[ActorIndex];
			UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("LEVEL actor %s (%s) live=%s base=%d ours=%d theirs=%d existence=%d changes=%d"),
				*Actor.Label, *Actor.ClassName, Actor.Live.IsValid() ? *Actor.Live->GetPathName() : TEXT("none"),
				Actor.bInBase, Actor.bInOurs, Actor.bInTheirs, Actor.bExistenceConflict, Actor.Changes.Num());
			for (const FLevelChange& Change : Actor.Changes)
			{
				UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("LEVEL   [%s] %s %s kind=%d in=%d%d%d | base=%s | ours=%s | theirs=%s"),
					*Change.Category, *Change.Component, *Change.Name, (int32)Change.Kind, Change.bInBase, Change.bInOurs, Change.bInTheirs, *Change.Base, *Change.Ours, *Change.Theirs);
			}
			for (const FLevelChange& Change : Actor.KeptSideChanges)
				UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("LEVEL   kept side: [%s] %s %s | base=%s | now=%s"), *Change.Category, *Change.Component, *Change.Name, *Change.Base, Actor.bInOurs ? *Change.Ours : *Change.Theirs);
		}
		for (const FString& Problem : Session.GetProblems())
			UE_LOG(LogGitBlueprintMergeTestCase, Warning, TEXT("LEVEL problem: %s"), *Problem);

		if (Choose.IsEmpty())
			return ReportFile.IsEmpty() || Session.WriteReport(ReportFile) ? 0 : 2;

		// "ours" first takes theirs, so every value is written back; "level" keeps every value as the level has it,
		// keep / delete decisions then take ours.
		const ELevelChoice Choice = Choose == TEXT("theirs") ? ELevelChoice::Theirs : Choose == TEXT("level") ? ELevelChoice::Level : ELevelChoice::Ours;
		if (Choice == ELevelChoice::Ours)
			Session.ChooseAll(INDEX_NONE, FString(), ELevelChoice::Theirs);
		if (Choice == ELevelChoice::Level)
			Session.ChooseAll(INDEX_NONE, FString(), ELevelChoice::Ours);
		Session.ChooseAll(INDEX_NONE, FString(), Choice);
		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("LEVEL all %s: %d, edited in level: %d, other dirty packages: %d"),
			*Choose, Session.IsAllChosen(INDEX_NONE, FString(), Choice), Session.NumEditedInLevel(), Session.NumOtherDirtyPackages());

		const bool bSaved = Session.IsAllDecided() && Session.Save();
		if (!ReportFile.IsEmpty())
			Session.WriteReport(ReportFile);
		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("LEVEL decided %d/%d, saved=%d"), Session.NumDecided(), Session.NumItems(), bSaved);
		return bSaved ? 0 : 2;
	}

	bool SaveAsset(UObject* Asset, const FString& File)
	{
		FSavePackageArgs Args;
		Args.TopLevelFlags = RF_Standalone;
		Args.Error = GLog;
		return UPackage::Save(Asset->GetPackage(), Asset, *File, Args).Result == ESavePackageResult::Success;
	}

	/**
	 * -DataFixtures: a data asset, a data table and a material instance, each as <Name>_Base/_Ours/_Theirs with
	 * clean changes on both sides and one conflict. Plus two data assets with arrays: one merged per element, one
	 * kept whole because ours inserted an element at the front.
	 */
	int32 WriteDataFixtures(const FString& OutDir, const FString& Only)
	{
		using namespace GitBlueprintMerge;

		struct FFixture
		{
			const TCHAR* Name;
			TFunction<UObject*(UPackage*)> MakeBase;
			TFunction<void(UObject*, bool)> Edit;
		};

		const FMaterialParameterInfo Roughness(TEXT("Roughness"));
		const FMaterialParameterInfo Metallic(TEXT("Metallic"));
		const FMaterialParameterInfo Tint(TEXT("Tint"));
		const FMaterialParameterInfo UseDetail(TEXT("UseDetail"));

		TArray<FFixture> Fixtures;
		Fixtures.Add({
			TEXT("DA_Fixture"),
			[](UPackage* Package) -> UObject*
			{
				UDataLayerAsset* Asset = NewObject<UDataLayerAsset>(Package, TEXT("DA_Fixture"), RF_Public | RF_Standalone);
				SetText(Asset, TEXT("DebugColor"), TEXT("(B=10,G=10,R=10,A=255)"));
				return Asset;
			},
			[](UObject* Asset, bool bOurs)
			{
				// Clean: different fields of the same struct, and different properties. Conflict: LoadFilter.
				SetText(Asset, TEXT("DebugColor"), bOurs ? TEXT("(B=10,G=10,R=255,A=255)") : TEXT("(B=10,G=200,R=10,A=255)"));
				SetText(Asset, bOurs ? TEXT("DataLayerType") : TEXT("bSupportsActorFilters"), bOurs ? TEXT("Editor") : TEXT("True"));
				SetText(Asset, TEXT("LoadFilter"), bOurs ? TEXT("ClientOnly") : TEXT("ServerOnly"));
			},
		});
		// SkeletalMeshes = ((SkeletalMesh=M<n>, AnimBlueprint=...), ...): a struct array split into elements and fields.
		auto Entries = [](TArray<FString> Meshes, TArray<FString> Anims)
		{
			TArray<FString> Items;
			for (int32 Index = 0; Index < Meshes.Num(); ++Index)
				Items.Add(FString::Printf(TEXT("(SkeletalMesh=\"/Game/%s.%s\",AnimBlueprint=%s)"), *Meshes[Index], *Meshes[Index],
					Anims[Index].IsEmpty() ? TEXT("None") : *FString::Printf(TEXT("\"/Game/%s.%s_C\""), *Anims[Index], *Anims[Index])));
			return TEXT("(") + FString::Join(Items, TEXT(",")) + TEXT(")");
		};
		Fixtures.Add({
			TEXT("DA_ArrayFixture"),
			[Entries](UPackage* Package) -> UObject*
			{
				UPreviewMeshCollection* Asset = NewObject<UPreviewMeshCollection>(Package, TEXT("DA_ArrayFixture"), RF_Public | RF_Standalone);
				SetText(Asset, TEXT("SkeletalMeshes"), *Entries({TEXT("M0"), TEXT("M1"), TEXT("M2"), TEXT("M3")}, {TEXT(""), TEXT(""), TEXT(""), TEXT("")}));
				return Asset;
			},
			[Entries](UObject* Asset, bool bOurs)
			{
				// Clean: different fields of element 0, ours element 1, theirs element 2 and a new element 4.
				// Conflict: AnimBlueprint of element 3 only.
				if (bOurs)
					SetText(Asset, TEXT("SkeletalMeshes"), *Entries({TEXT("M0_Ours"), TEXT("M1_Ours"), TEXT("M2"), TEXT("M3")}, {TEXT(""), TEXT(""), TEXT(""), TEXT("ABP_Ours")}));
				else
					SetText(Asset, TEXT("SkeletalMeshes"), *Entries({TEXT("M0"), TEXT("M1"), TEXT("M2_Theirs"), TEXT("M3"), TEXT("M4")}, {TEXT("ABP_Theirs0"), TEXT(""), TEXT(""), TEXT("ABP_Theirs"), TEXT("")}));
			},
		});
		Fixtures.Add({
			TEXT("DA_ShiftFixture"),
			[](UPackage* Package) -> UObject*
			{
				UPrimaryAssetLabel* Asset = NewObject<UPrimaryAssetLabel>(Package, TEXT("DA_ShiftFixture"), RF_Public | RF_Standalone);
				SetText(Asset, TEXT("ExplicitAssets"), TEXT("(\"/Game/A.A\",\"/Game/B.B\",\"/Game/C.C\")"));
				return Asset;
			},
			[](UObject* Asset, bool bOurs)
			{
				// Conflict: ours put an element in front of the others, so theirs' edit of the last one can't be matched by index.
				SetText(Asset, TEXT("ExplicitAssets"), bOurs ? TEXT("(\"/Game/X.X\",\"/Game/A.A\",\"/Game/B.B\",\"/Game/C.C\")") : TEXT("(\"/Game/A.A\",\"/Game/B.B\",\"/Game/C2.C2\")"));
			},
		});
		Fixtures.Add({
			TEXT("DT_Fixture"),
			[](UPackage* Package) -> UObject*
			{
				UDataTable* Table = NewObject<UDataTable>(Package, TEXT("DT_Fixture"), RF_Public | RF_Standalone);
				Table->RowStruct = FindObject<UScriptStruct>(nullptr, TEXT("/Script/GameplayTags.GameplayTagTableRow"));
				for (const TCHAR* Row : {TEXT("A"), TEXT("B"), TEXT("C")})
				{
					SetRow(Table, Row, TEXT("Tag"), *FString::Printf(TEXT("Fixture.%s"), Row));
					SetRow(Table, Row, TEXT("DevComment"), TEXT("base"));
				}
				return Table;
			},
			[](UObject* Asset, bool bOurs)
			{
				UDataTable* Table = CastChecked<UDataTable>(Asset);
				if (bOurs)
				{
					SetRow(Table, TEXT("A"), TEXT("DevComment"), TEXT("ours"));
					FDataTableEditorUtils::RemoveRow(Table, TEXT("C"));
					SetRow(Table, TEXT("D"), TEXT("Tag"), TEXT("Fixture.D"));
				}
				else
				{
					// Clean: another field of A, row B, a new row E. Conflict: C, which ours removed.
					SetRow(Table, TEXT("A"), TEXT("Tag"), TEXT("Fixture.A2"));
					SetRow(Table, TEXT("B"), TEXT("DevComment"), TEXT("theirs"));
					SetRow(Table, TEXT("C"), TEXT("DevComment"), TEXT("theirs"));
					SetRow(Table, TEXT("E"), TEXT("Tag"), TEXT("Fixture.E"));
				}
			},
		});
		Fixtures.Add({
			TEXT("MI_Fixture"),
			[Roughness](UPackage* Package) -> UObject*
			{
				UMaterialInstanceConstant* Instance = NewObject<UMaterialInstanceConstant>(Package, TEXT("MI_Fixture"), RF_Public | RF_Standalone);
				Instance->SetParentEditorOnly(LoadObject<UMaterial>(nullptr, TEXT("/Engine/EngineMaterials/DefaultMaterial.DefaultMaterial")));
				Instance->SetScalarParameterValueEditorOnly(Roughness, 0.5f);
				Instance->PostEditChange();
				return Instance;
			},
			[=](UObject* Asset, bool bOurs)
			{
				UMaterialInstanceConstant* Instance = CastChecked<UMaterialInstanceConstant>(Asset);
				if (bOurs)
				{
					// Conflict: Roughness on both sides. Clean: a new vector parameter.
					Instance->SetScalarParameterValueEditorOnly(Roughness, 0.7f);
					Instance->SetVectorParameterValueEditorOnly(Tint, FLinearColor(1.0f, 0.0f, 0.0f));
				}
				else
				{
					// Clean: a new scalar, a static switch, a base property override.
					Instance->SetScalarParameterValueEditorOnly(Roughness, 0.2f);
					Instance->SetScalarParameterValueEditorOnly(Metallic, 1.0f);
					Instance->SetStaticSwitchParameterValueEditorOnly(UseDetail, true);
					Instance->BasePropertyOverrides.bOverride_TwoSided = true;
					Instance->BasePropertyOverrides.TwoSided = true;
				}
				Instance->PostEditChange();
			},
		});

		for (const FFixture& Fixture : Fixtures)
		{
			if (!Only.IsEmpty() && Only != Fixture.Name)
				continue;

			const FString PackageName = FString(TEXT("/Game/GBMFixtures/")) + Fixture.Name;
			const FString BaseFile = FPaths::Combine(OutDir, FString(Fixture.Name) + TEXT("_Base.uasset"));
			UObject* Base = Fixture.MakeBase(CreatePackage(*PackageName));
			if (!SaveAsset(Base, BaseFile))
				return 2;
			Base->GetPackage()->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureBase_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);

			for (const bool bOurs : {true, false})
			{
				const FString OutFile = FPaths::Combine(OutDir, FString(Fixture.Name) + (bOurs ? TEXT("_Ours.uasset") : TEXT("_Theirs.uasset")));
				FRevision Revision;
				if (!LoadRevision(BaseFile, bOurs ? TEXT("Ours") : TEXT("Theirs"), Revision))
					return 2;
				RenameRevision(Revision, PackageName, OutFile);
				Fixture.Edit(Revision.Asset, bOurs);

				TArray<FString> Problems;
				const bool bSaved = SaveRevision(Revision, OutFile, Problems);
				Revision.Package->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureDone_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);
				ReleaseRevision(Revision);
				if (!bSaved)
					return 2;
			}
			UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("Wrote %s_Base/_Ours/_Theirs"), Fixture.Name);
		}
		return 0;
	}

	/** Print String node in Graph at (X, Y) saying Text. */
	UK2Node_CallFunction* AddPrint(UEdGraph* Graph, const TCHAR* Text, int32 X, int32 Y)
	{
		FGraphNodeCreator<UK2Node_CallFunction> Creator(*Graph);
		UK2Node_CallFunction* Node = Creator.CreateNode();
		Node->SetFromFunction(UKismetSystemLibrary::StaticClass()->FindFunctionByName(GET_FUNCTION_NAME_CHECKED(UKismetSystemLibrary, PrintString)));
		Node->NodePosX = X;
		Node->NodePosY = Y;
		Creator.Finalize();
		GetDefault<UEdGraphSchema_K2>()->TrySetDefaultValue(*Node->FindPin(TEXT("InString")), Text);
		return Node;
	}

	void Connect(UEdGraphNode* From, const FName& FromPin, UEdGraphNode* To, const FName& ToPin)
	{
		if (!From || !To || !GetDefault<UEdGraphSchema_K2>()->TryCreateConnection(From->FindPin(FromPin), To->FindPin(ToPin)))
			UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Could not connect %s -> %s."), *FromPin.ToString(), *ToPin.ToString());
	}

	UEdGraph* AddFunction(UBlueprint* Blueprint, const TCHAR* Name, const TCHAR* Text)
	{
		UEdGraph* Graph = FBlueprintEditorUtils::CreateNewGraph(Blueprint, FName(Name), UEdGraph::StaticClass(), UEdGraphSchema_K2::StaticClass());
		FBlueprintEditorUtils::AddFunctionGraph<UClass>(Blueprint, Graph, /*bIsUserCreated=*/true, nullptr);
		UEdGraphNode* Entry = nullptr;
		for (UEdGraphNode* Node : Graph->Nodes)
		{
			if (Node && Node->IsA<UK2Node_FunctionEntry>())
				Entry = Node;
		}
		Connect(Entry, UEdGraphSchema_K2::PN_Then, AddPrint(Graph, Text, 300, 0), UEdGraphSchema_K2::PN_Execute);
		return Graph;
	}

	void AddVariable(UBlueprint* Blueprint, const TCHAR* Name, const FName& Category, const FName& SubCategory, const TCHAR* Default, const TCHAR* VarCategory = nullptr)
	{
		FEdGraphPinType Type;
		Type.PinCategory = Category;
		Type.PinSubCategory = SubCategory;
		FBlueprintEditorUtils::AddMemberVariable(Blueprint, FName(Name), Type, Default);
		if (VarCategory)
			FBlueprintEditorUtils::SetBlueprintVariableCategory(Blueprint, FName(Name), nullptr, FText::FromString(VarCategory));
	}

	/** Class defaults live on the generated class' default object; set them after compiling. */
	void SetDefault(UBlueprint* Blueprint, const TCHAR* Name, const TCHAR* Value)
	{
		UObject* Defaults = Blueprint->GeneratedClass->GetDefaultObject();
		SetText(Defaults->GetClass(), Defaults, Defaults, Name, Value);
	}

	UObject* ComponentOf(UBlueprint* Blueprint, const TCHAR* Name)
	{
		USCS_Node* Node = Blueprint->SimpleConstructionScript->FindSCSNode(FName(Name));
		return Node ? Node->ComponentTemplate.Get() : nullptr;
	}

	void Compile(UBlueprint* Blueprint)
	{
		FBlueprintEditorUtils::MarkBlueprintAsStructurallyModified(Blueprint);
		FKismetEditorUtilities::CompileBlueprint(Blueprint, EBlueprintCompileOptions::SkipGarbageCollection);
	}

	/**
	 * -BlueprintFixture: BP_Fixture_Base/_Ours/_Theirs, an actor Blueprint with changes on both sides in the event
	 * graph, a function, member variables, class defaults and components, and one conflict in each of these:
	 * the BeginPlay message, the Health class default, the light's intensity.
	 */
	int32 WriteBlueprintFixture(const FString& OutDir)
	{
		using namespace GitBlueprintMerge;

		const FString PackageName = TEXT("/Game/GBMFixtures/BP_Fixture");
		const FString BaseFile = FPaths::Combine(OutDir, TEXT("BP_Fixture_Base.uasset"));
		const FName Real = UEdGraphSchema_K2::PC_Real;
		const FName Double = UEdGraphSchema_K2::PC_Double;

		{
			UPackage* Package = CreatePackage(*PackageName);
			UBlueprint* Blueprint = FKismetEditorUtilities::CreateBlueprint(AActor::StaticClass(), Package, TEXT("BP_Fixture"), BPTYPE_Normal,
				UBlueprint::StaticClass(), UBlueprintGeneratedClass::StaticClass());

			// Components: a mesh at the root and a light under it.
			USimpleConstructionScript* SCS = Blueprint->SimpleConstructionScript;
			USCS_Node* Mesh = SCS->CreateNode(UStaticMeshComponent::StaticClass(), TEXT("Mesh"));
			SCS->AddNode(Mesh);
			USCS_Node* Light = SCS->CreateNode(UPointLightComponent::StaticClass(), TEXT("Light"));
			Mesh->AddChildNode(Light);
			CastChecked<UPointLightComponent>(Light->ComponentTemplate)->Intensity = 3000.0f;

			AddVariable(Blueprint, TEXT("Health"), Real, Double, TEXT("100.0"), TEXT("Stats"));
			AddVariable(Blueprint, TEXT("Speed"), Real, Double, TEXT("300.0"), TEXT("Stats"));
			AddVariable(Blueprint, TEXT("DisplayName"), UEdGraphSchema_K2::PC_String, NAME_None, TEXT("Door"));

			// Event graph: only our own BeginPlay -> Print String.
			UEdGraph* EventGraph = FBlueprintEditorUtils::FindEventGraph(Blueprint);
			for (UEdGraphNode* Node : TArray<UEdGraphNode*>(EventGraph->Nodes))
				FBlueprintEditorUtils::RemoveNode(Blueprint, Node, true);

			FGraphNodeCreator<UK2Node_Event> EventCreator(*EventGraph);
			UK2Node_Event* BeginPlay = EventCreator.CreateNode();
			BeginPlay->EventReference.SetExternalMember(TEXT("ReceiveBeginPlay"), AActor::StaticClass());
			BeginPlay->bOverrideFunction = true;
			EventCreator.Finalize();
			Connect(BeginPlay, UEdGraphSchema_K2::PN_Then, AddPrint(EventGraph, TEXT("Base: BeginPlay"), 300, 0), UEdGraphSchema_K2::PN_Execute);

			AddFunction(Blueprint, TEXT("Describe"), TEXT("Base: describe"));

			Compile(Blueprint);
			SetDefault(Blueprint, TEXT("InitialLifeSpan"), TEXT("0.0"));
			if (!SaveAsset(Blueprint, BaseFile))
				return 2;
			Package->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureBase_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);
		}

		for (const bool bOurs : {true, false})
		{
			const FString OutFile = FPaths::Combine(OutDir, bOurs ? TEXT("BP_Fixture_Ours.uasset") : TEXT("BP_Fixture_Theirs.uasset"));
			FRevision Revision;
			if (!LoadRevision(BaseFile, bOurs ? TEXT("Ours") : TEXT("Theirs"), Revision))
				return 2;
			RenameRevision(Revision, PackageName, OutFile);

			UBlueprint* Blueprint = Revision.Blueprint;
			const UEdGraphSchema_K2* Schema = GetDefault<UEdGraphSchema_K2>();
			UEdGraphNode* Print = FindNode(Blueprint, TEXT("Print String"), TEXT("InString"), TEXT("Base: BeginPlay"));
			UEdGraphNode* Describe = FindNode(Blueprint, TEXT("Print String"), TEXT("InString"), TEXT("Base: describe"));
			UPointLightComponent* Light = Cast<UPointLightComponent>(ComponentOf(Blueprint, TEXT("Light")));
			UStaticMeshComponent* Mesh = Cast<UStaticMeshComponent>(ComponentOf(Blueprint, TEXT("Mesh")));
			if (!Print || !Describe || !Light || !Mesh)
			{
				ReleaseRevision(Revision);
				return 2;
			}

			if (bOurs)
			{
				// Conflict: the BeginPlay message. Clean: a second message after it.
				Schema->TrySetDefaultValue(*Print->FindPin(TEXT("InString")), TEXT("Ours: BeginPlay"));
				Connect(Print, UEdGraphSchema_K2::PN_Then, AddPrint(Print->GetGraph(), TEXT("Ours: ready"), 600, 0), UEdGraphSchema_K2::PN_Execute);
				// Clean: a new variable.
				AddVariable(Blueprint, TEXT("Armor"), UEdGraphSchema_K2::PC_Int, NAME_None, TEXT("5"), TEXT("Stats"));
				// Conflict: light intensity. Clean: light color.
				Light->Intensity = 5000.0f;
				Light->LightColor = FColor(255, 80, 80);
			}
			else
			{
				Schema->TrySetDefaultValue(*Print->FindPin(TEXT("InString")), TEXT("Theirs: BeginPlay"));
				// Clean: the function's message, and a new function.
				Schema->TrySetDefaultValue(*Describe->FindPin(TEXT("InString")), TEXT("Theirs: describe"));
				AddFunction(Blueprint, TEXT("ResetStats"), TEXT("Theirs: reset"));
				AddVariable(Blueprint, TEXT("Ammo"), UEdGraphSchema_K2::PC_Int, NAME_None, TEXT("30"), TEXT("Combat"));
				Light->Intensity = 2000.0f;
				// Clean: a setting of the mesh.
				Mesh->CastShadow = false;
			}

			Compile(Blueprint);

			// Class defaults. Conflict: Health. Clean: DisplayName (ours), Speed and InitialLifeSpan (theirs).
			SetDefault(Blueprint, TEXT("Health"), bOurs ? TEXT("150.0") : TEXT("80.0"));
			if (bOurs)
			{
				SetDefault(Blueprint, TEXT("DisplayName"), TEXT("Ours door"));
			}
			else
			{
				SetDefault(Blueprint, TEXT("Speed"), TEXT("450.0"));
				SetDefault(Blueprint, TEXT("InitialLifeSpan"), TEXT("10.0"));
			}

			TArray<FString> Problems;
			const bool bSaved = SaveRevision(Revision, OutFile, Problems);
			Revision.Package->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureDone_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);
			ReleaseRevision(Revision);
			if (!bSaved)
				return 2;
		}

		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("Wrote BP_Fixture_Base/_Ours/_Theirs"));
		return 0;
	}

	/** A Blueprint made by an editor factory found by class path (some factories aren't exported). */
	UBlueprint* CreateWithFactory(const TCHAR* FactoryClass, const TCHAR* AssetClass, const TCHAR* Name, TFunctionRef<void(UObject*)> Setup)
	{
		UClass* Class = FindObject<UClass>(nullptr, FactoryClass);
		UClass* Asset = FindObject<UClass>(nullptr, AssetClass);
		if (!Class || !Asset)
		{
			UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("%s or %s not found."), FactoryClass, AssetClass);
			return nullptr;
		}

		UFactory* Factory = NewObject<UFactory>(GetTransientPackage(), Class);
		Setup(Factory);
		UPackage* Package = CreatePackage(*(FString(TEXT("/Game/GBMFixtures/")) + Name));
		return Cast<UBlueprint>(Factory->FactoryCreateNew(Asset, Package, FName(Name), RF_Public | RF_Standalone | RF_Transactional, nullptr, GWarn));
	}

	/**
	 * Writes <Name>_Base/_Ours/_Theirs: MakeBase builds the base Blueprint in its package, Edit changes a loaded copy
	 * for each side (it is compiled afterwards).
	 */
	int32 WriteBlueprintSides(const FString& OutDir, const TCHAR* Name, TFunctionRef<UBlueprint*()> MakeBase, TFunctionRef<bool(UBlueprint*, bool)> Edit)
	{
		using namespace GitBlueprintMerge;

		const FString PackageName = FString(TEXT("/Game/GBMFixtures/")) + Name;
		const FString BaseFile = FPaths::Combine(OutDir, FString(Name) + TEXT("_Base.uasset"));
		{
			UBlueprint* Blueprint = MakeBase();
			if (!Blueprint)
				return 2;
			Compile(Blueprint);
			if (!SaveAsset(Blueprint, BaseFile))
				return 2;
			Blueprint->GetPackage()->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureBase_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);
		}

		for (const bool bOurs : {true, false})
		{
			const FString OutFile = FPaths::Combine(OutDir, FString(Name) + (bOurs ? TEXT("_Ours.uasset") : TEXT("_Theirs.uasset")));
			FRevision Revision;
			if (!LoadRevision(BaseFile, bOurs ? TEXT("Ours") : TEXT("Theirs"), Revision))
				return 2;
			RenameRevision(Revision, PackageName, OutFile);

			const bool bEdited = Edit(Revision.Blueprint, bOurs);
			if (bEdited)
				Compile(Revision.Blueprint);

			TArray<FString> Problems;
			const bool bSaved = bEdited && SaveRevision(Revision, OutFile, Problems);
			Revision.Package->Rename(*FString::Printf(TEXT("/Temp/GBM_FixtureDone_%s"), *FGuid::NewGuid().ToString()), nullptr, REN_DontCreateRedirectors | REN_NonTransactional);
			ReleaseRevision(Revision);
			if (!bSaved)
				return 2;
		}

		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("Wrote %s_Base/_Ours/_Theirs"), Name);
		return 0;
	}

	UWidgetTree* WidgetTreeOf(UBlueprint* Blueprint)
	{
		const FObjectProperty* Property = FindFProperty<FObjectProperty>(Blueprint->GetClass(), TEXT("WidgetTree"));
		return Property ? Cast<UWidgetTree>(Property->GetObjectPropertyValue_InContainer(Blueprint)) : nullptr;
	}

	/** A widget made in Blueprint's tree, registered the way the designer does it. */
	template <typename T>
	T* AddWidget(UBlueprint* Blueprint, const TCHAR* Name)
	{
		T* Widget = WidgetTreeOf(Blueprint)->ConstructWidget<T>(T::StaticClass(), Name);
		if (const FMapProperty* Guids = FindFProperty<FMapProperty>(Blueprint->GetClass(), TEXT("WidgetVariableNameToGuidMap")))
		{
			FScriptMapHelper Map(Guids, Guids->ContainerPtrToValuePtr<void>(Blueprint));
			const FName Key(Name);
			const FGuid Guid = FGuid::NewGuid();
			Map.AddPair(&Key, &Guid);
		}
		return Widget;
	}

	/**
	 * -WidgetFixture: WBP_Fixture_Base/_Ours/_Theirs. Ours adds a variable; theirs changes a Class Setting (merged)
	 * and the widget tree: the title's text and a new button (listed as unsupported, not merged).
	 */
	int32 WriteWidgetFixture(const FString& OutDir)
	{
		auto MakeBase = []() -> UBlueprint*
		{
			UBlueprint* Blueprint = CreateWithFactory(TEXT("/Script/UMGEditor.WidgetBlueprintFactory"), TEXT("/Script/UMGEditor.WidgetBlueprint"), TEXT("WBP_Fixture"),
				[](UObject* Factory) { SetText(Factory, TEXT("ParentClass"), TEXT("/Script/UMG.UserWidget")); });
			UWidgetTree* Tree = Blueprint ? WidgetTreeOf(Blueprint) : nullptr;
			if (!Tree)
				return nullptr;

			UCanvasPanel* Root = AddWidget<UCanvasPanel>(Blueprint, TEXT("Root"));
			Tree->RootWidget = Root;
			UTextBlock* Title = AddWidget<UTextBlock>(Blueprint, TEXT("Title"));
			Title->SetText(FText::FromString(TEXT("Base title")));
			Root->AddChild(Title);
			return Blueprint;
		};

		auto Edit = [](UBlueprint* Blueprint, bool bOurs)
		{
			UWidgetTree* Tree = WidgetTreeOf(Blueprint);
			UCanvasPanel* Root = Tree ? Cast<UCanvasPanel>(Tree->RootWidget) : nullptr;
			UTextBlock* Title = Tree ? Cast<UTextBlock>(Tree->FindWidget(TEXT("Title"))) : nullptr;
			if (!Root || !Title)
			{
				UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Widget tree of WBP_Fixture not found."));
				return false;
			}

			if (bOurs)
			{
				AddVariable(Blueprint, TEXT("Score"), UEdGraphSchema_K2::PC_Int, NAME_None, TEXT("0"));
			}
			else
			{
				Blueprint->BlueprintDescription = TEXT("Theirs description");
				Title->SetText(FText::FromString(TEXT("Theirs title")));
				Root->AddChild(AddWidget<UButton>(Blueprint, TEXT("PlayButton")));
			}
			return true;
		};

		return WriteBlueprintSides(OutDir, TEXT("WBP_Fixture"), MakeBase, Edit);
	}

	/**
	 * -AnimFixture: ABP_Fixture_Base/_Ours/_Theirs, a template Anim Blueprint with a Slot node in its AnimGraph.
	 * Ours adds a variable; theirs changes a setting of the Slot node and a Class Setting. Everything merges.
	 */
	int32 WriteAnimFixture(const FString& OutDir)
	{
		auto FindSlot = [](const UBlueprint* Blueprint) -> UEdGraphNode*
		{
			for (const UEdGraph* Graph : Blueprint->FunctionGraphs)
			{
				for (UEdGraphNode* Node : Graph ? Graph->Nodes : TArray<TObjectPtr<UEdGraphNode>>())
				{
					if (Node && Node->GetClass()->GetName() == TEXT("AnimGraphNode_Slot"))
						return Node;
				}
			}
			UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Slot node of ABP_Fixture not found."));
			return nullptr;
		};

		auto MakeBase = []() -> UBlueprint*
		{
			UBlueprint* Blueprint = CreateWithFactory(TEXT("/Script/UnrealEd.AnimBlueprintFactory"), TEXT("/Script/Engine.AnimBlueprint"), TEXT("ABP_Fixture"),
				[](UObject* Factory)
				{
					SetText(Factory, TEXT("ParentClass"), TEXT("/Script/Engine.AnimInstance"));
					SetText(Factory, TEXT("bTemplate"), TEXT("True"));
				});
			UClass* SlotClass = FindObject<UClass>(nullptr, TEXT("/Script/AnimGraph.AnimGraphNode_Slot"));
			UEdGraph* AnimGraph = nullptr;
			for (UEdGraph* Graph : Blueprint ? Blueprint->FunctionGraphs : TArray<TObjectPtr<UEdGraph>>())
			{
				if (Graph && Graph->GetFName() == TEXT("AnimGraph"))
					AnimGraph = Graph;
			}
			if (!SlotClass || !AnimGraph)
			{
				UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Could not set up ABP_Fixture."));
				return nullptr;
			}

			UEdGraphNode* Slot = NewObject<UEdGraphNode>(AnimGraph, SlotClass, NAME_None, RF_Transactional);
			AnimGraph->AddNode(Slot, /*bFromUI=*/false, /*bSelectNewNode=*/false);
			Slot->CreateNewGuid();
			Slot->PostPlacedNewNode();
			Slot->AllocateDefaultPins();
			Slot->NodePosX = -300;
			return Blueprint;
		};

		auto Edit = [&FindSlot](UBlueprint* Blueprint, bool bOurs)
		{
			UEdGraphNode* Slot = FindSlot(Blueprint);
			const FStructProperty* NodeProperty = Slot ? FindFProperty<FStructProperty>(Slot->GetClass(), TEXT("Node")) : nullptr;
			if (!NodeProperty)
				return false;

			if (bOurs)
			{
				AddVariable(Blueprint, TEXT("Speed"), UEdGraphSchema_K2::PC_Real, UEdGraphSchema_K2::PC_Double, TEXT("0.0"));
			}
			else
			{
				SetText(NodeProperty->Struct, NodeProperty->ContainerPtrToValuePtr<void>(Slot), Slot, TEXT("bAlwaysUpdateSourcePose"), TEXT("True"));
				SetText(Blueprint, TEXT("bUseMultiThreadedAnimationUpdate"), TEXT("False"));
			}
			return true;
		};

		return WriteBlueprintSides(OutDir, TEXT("ABP_Fixture"), MakeBase, Edit);
	}

	/** -Dump=<file>: every fact of the asset, to check a merged result. */
	int32 DumpAsset(const FString& File)
	{
		using namespace GitBlueprintMerge;

		FRevision Revision;
		if (!LoadRevision(File, TEXT("Dump"), Revision))
			return 2;

		const FSnapshot Snap = TakeAssetSnapshot(Revision.Asset);
		TArray<FString> Keys;
		Snap.Facts.GetKeys(Keys);
		Keys.Sort();
		for (const FString& Key : Keys)
			UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("FACT %s = %s"), *Key, *Snap.Facts[Key]);
		ReleaseRevision(Revision);
		return 0;
	}

	/** -CopyCheck -Ours=<bp> -Theirs=<bp>: copies every Print String of theirs into ours (as "Copy selected to result" does) and logs what landed. */
	int32 CopyCheck(const FString& OursFile, const FString& TheirsFile)
	{
		using namespace GitBlueprintMerge;

		FRevision Ours, Theirs;
		if (!LoadRevision(OursFile, TEXT("Ours"), Ours) || !LoadRevision(TheirsFile, TEXT("Theirs"), Theirs) || !Ours.Blueprint || !Theirs.Blueprint)
			return 2;

		auto Count = [](UBlueprint* Blueprint)
		{
			TArray<UEdGraph*> Graphs;
			Blueprint->GetAllGraphs(Graphs);
			int32 Num = 0;
			for (const UEdGraph* Graph : Graphs)
				Num += Graph ? Graph->Nodes.Num() : 0;
			return Num;
		};

		TArray<UEdGraphNode*> Nodes;
		TArray<UEdGraph*> Graphs;
		Theirs.Blueprint->GetAllGraphs(Graphs);
		for (const UEdGraph* Graph : Graphs)
			for (UEdGraphNode* Node : Graph->Nodes)
				if (Cast<UK2Node_CallFunction>(Node))
					Nodes.Add(Node);

		const int32 Before = Count(Ours.Blueprint);
		FString Problem;
		const FVector2D DropAt(1000.0, 500.0);
		TArray<UEdGraphNode*> Copies;
		{
			// As in the merge window: inside an undo transaction.
			const FScopedTransaction Transaction(FText::FromString(TEXT("CopyCheck")));
			Copies = CopyNodes(Nodes, Theirs.Blueprint, Ours.Blueprint, Problem, &DropAt);
		}
		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("COPY selected %d, copied %d, nodes %d -> %d, problem '%s'"), Nodes.Num(), Copies.Num(), Before, Count(Ours.Blueprint), *Problem);
		for (const UEdGraphNode* Copy : Copies)
		{
			int32 Links = 0;
			for (const UEdGraphPin* Pin : Copy->Pins)
			{
				for (const UEdGraphPin* Linked : Pin->LinkedTo)
				{
					++Links;
					const UEdGraphNode* Other = Linked->GetOwningNode();
					UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("COPY    %s.%s -> %s (%s).%s"), *Copy->GetName(), *Pin->PinName.ToString(), *Other->GetName(),
						Copies.Contains(Other) ? TEXT("a copy") : TEXT("existing"), *Linked->PinName.ToString());
				}
			}
			UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("COPY  %s in %s at %d,%d, in graph list: %s, links %d"), *Copy->GetNodeTitle(ENodeTitleType::ListView).ToString(),
				*Copy->GetGraph()->GetName(), Copy->NodePosX, Copy->NodePosY, Copy->GetGraph()->Nodes.Contains(Copy) ? TEXT("yes") : TEXT("no"), Links);
		}

		ReleaseRevision(Ours);
		ReleaseRevision(Theirs);
		return Copies.Num() > 0 ? 0 : 1;
	}
}


UGitBlueprintMergeTestCaseCommandlet::UGitBlueprintMergeTestCaseCommandlet()
{
	IsClient = false;
	IsServer = false;
	IsEditor = true;
	LogToConsole = true;
	ShowErrorCount = false;
}

int32 UGitBlueprintMergeTestCaseCommandlet::Main(const FString& Params)
{
	using namespace GitBlueprintMerge;

	FString BaseFile, OutDir, PackageName, DumpFile;
	FParse::Value(*Params, TEXT("Base="), BaseFile);
	FParse::Value(*Params, TEXT("OutDir="), OutDir);
	FParse::Value(*Params, TEXT("PackageName="), PackageName);

	if (FParse::Value(*Params, TEXT("Dump="), DumpFile))
		return DumpAsset(DumpFile);
	if (FParse::Param(*Params, TEXT("CopyCheck")))
	{
		FString OursFile, TheirsFile;
		FParse::Value(*Params, TEXT("Ours="), OursFile);
		FParse::Value(*Params, TEXT("Theirs="), TheirsFile);
		return CopyCheck(OursFile, TheirsFile);
	}
	if (FParse::Param(*Params, TEXT("LevelMergeCheck")))
	{
		FString Manifest, Choose, Report;
		FParse::Value(*Params, TEXT("Manifest="), Manifest);
		FParse::Value(*Params, TEXT("Choose="), Choose);
		FParse::Value(*Params, TEXT("Report="), Report);
		return LevelMergeCheck(Manifest, Choose, Report);
	}
	if (FParse::Param(*Params, TEXT("ActorLoadCheck")))
	{
		FString Level, OursFile, TheirsFile;
		FParse::Value(*Params, TEXT("Level="), Level);
		FParse::Value(*Params, TEXT("Ours="), OursFile);
		FParse::Value(*Params, TEXT("Theirs="), TheirsFile);
		return ActorLoadCheck(Level, BaseFile, OursFile, TheirsFile);
	}
	if (FParse::Param(*Params, TEXT("DataFixtures")) && !OutDir.IsEmpty())
	{
		FString Only;
		FParse::Value(*Params, TEXT("Only="), Only);
		return WriteDataFixtures(OutDir, Only);
	}
	if (FParse::Param(*Params, TEXT("BlueprintFixture")) && !OutDir.IsEmpty())
		return WriteBlueprintFixture(OutDir);
	if (FParse::Param(*Params, TEXT("WidgetFixture")) && !OutDir.IsEmpty())
		return WriteWidgetFixture(OutDir);
	if (FParse::Param(*Params, TEXT("AnimFixture")) && !OutDir.IsEmpty())
		return WriteAnimFixture(OutDir);

	if (BaseFile.IsEmpty() || OutDir.IsEmpty())
	{
		UE_LOG(LogGitBlueprintMergeTestCase, Error, TEXT("Usage: -run=GitBlueprintMergeTestCase -Base=<file> -OutDir=<dir> [-PackageName=<name>]"));
		return 2;
	}

	const UEdGraphSchema_K2* Schema = GetDefault<UEdGraphSchema_K2>();
	for (const bool bOurs : {true, false})
	{
		const TCHAR* Side = bOurs ? TEXT("Ours") : TEXT("Theirs");
		const FString OutFile = FPaths::Combine(OutDir, FString(Side) + TEXT(".uasset"));

		FRevision Revision;
		if (!LoadRevision(BaseFile, Side, Revision))
			return 2;
		RenameRevision(Revision, PackageName, OutFile);

		UBlueprint* Blueprint = Revision.Blueprint;
		UEdGraphNode* PrintBase = FindNode(Blueprint, TEXT("Print String"), TEXT("InString"), TEXT("Base: BeginPlay"));
		UEdGraphNode* PrintAbove = FindNode(Blueprint, TEXT("Print String"), TEXT("InString"), TEXT("Above ground"));
		UEdGraphNode* Literal = FindNode(Blueprint, TEXT("Make Literal Int"));
		UEdGraphNode* Branch = FindNode(Blueprint, TEXT("Branch"));
		UEdGraphNode* BreakVector = FindNode(Blueprint, TEXT("Break Vector"));
		UEdGraphNode* Tick = FindNode(Blueprint, TEXT("Event Tick"));
		if (!PrintBase || !PrintAbove || !Literal || !Branch || !BreakVector || !Tick)
		{
			ReleaseRevision(Revision);
			return 2;
		}

		if (bOurs)
		{
			// Conflict: same pin, different values.
			Schema->TrySetDefaultValue(*PrintBase->FindPin(FName(TEXT("InString"))), TEXT("Ours: BeginPlay"));
			// Conflict: ours removes a node theirs edits.
			FBlueprintEditorUtils::RemoveNode(Blueprint, Literal, true);
			// Conflict: Tick.then takes one link; each side connects it elsewhere.
			Schema->TryCreateConnection(Tick->FindPin(UEdGraphSchema_K2::PN_Then), PrintAbove->FindPin(UEdGraphSchema_K2::PN_Execute));
			// Clean: only ours comments the Branch node.
			Branch->NodeComment = TEXT("Checked by ours");
			Branch->bCommentBubbleVisible = true;
		}
		else
		{
			Schema->TrySetDefaultValue(*PrintBase->FindPin(FName(TEXT("InString"))), TEXT("Theirs: BeginPlay"));
			Schema->TrySetDefaultValue(*Literal->FindPin(FName(TEXT("Value"))), TEXT("5"));
			Schema->TryCreateConnection(Tick->FindPin(UEdGraphSchema_K2::PN_Then), PrintBase->FindPin(UEdGraphSchema_K2::PN_Execute));
			// Clean: only theirs moves Break Vector.
			BreakVector->NodePosX += 160;
		}

		FBlueprintEditorUtils::MarkBlueprintAsStructurallyModified(Blueprint);
		FKismetEditorUtilities::CompileBlueprint(Blueprint, EBlueprintCompileOptions::SkipGarbageCollection);

		TArray<FString> Problems;
		const bool bSaved = SaveRevision(Revision, OutFile, Problems);
		ReleaseRevision(Revision);
		if (!bSaved)
			return 2;

		UE_LOG(LogGitBlueprintMergeTestCase, Display, TEXT("Wrote %s"), *OutFile);
	}

	return 0;
}
