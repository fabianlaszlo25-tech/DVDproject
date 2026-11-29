using System;
using System.Collections.Generic;
using UnityEngine;

namespace Story
{
    /// <summary>
    /// Manager object in the scene hierarchy providing the serialized deck of telephone calls.
    /// Can be inspected and edited directly in the Unity Inspector.
    /// Allows typing story narrative text, assigning custom portrait Sprites, and tuning choice outcomes.
    /// </summary>
    public class StoryManager : MonoBehaviour
    {
        public static StoryManager Instance { get; private set; }

        [Header("Canvas Reference")]
        [Tooltip("Reference to the StoryCardCanvas in the hierarchy.")]
        public StoryCardController storyCardCanvas;

        [Header("Camera Configuration")]
        [Tooltip("Camera used for rendering the story canvas (usually the Main Camera with SmoothCameraFollow).")]
        public Camera targetCamera;

        [Header("Story Calls Deck (Editable in Inspector)")]
        [Tooltip("Calls that ring during regular gameplay. Edit narrative, choices, sprites, and stat deltas here.")]
        public List<StoryCardData> calls = new List<StoryCardData>();

        [Header("Climactic Day 3 Finale Call")]
        [Tooltip("Triggered during Day 3 of post-max endgame.")]
        public StoryCardData climacticCall;

        [Header("Deck State")]
        [SerializeField] private int currentCallIndex = 0;

        public static StoryManager EnsureInstanceInScene()
        {
            if (Instance != null) return Instance;

            StoryManager existing = FindObjectOfType<StoryManager>(true);
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            GameObject go = new GameObject("StoryManager");
            existing = go.AddComponent<StoryManager>();
            Instance = existing;
            return existing;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (calls == null || calls.Count == 0)
            {
                PopulateDefaultDeck();
            }
            ApplyDesignDocCallOverrides();

            if (storyCardCanvas == null)
            {
                storyCardCanvas = FindObjectOfType<StoryCardController>(true);
            }

            if (targetCamera != null && storyCardCanvas != null && storyCardCanvas.targetCamera == null)
            {
                storyCardCanvas.targetCamera = targetCamera;
            }
        }

        private void Reset()
        {
            PopulateDefaultDeck();
        }

        public StoryCardData GetNextCall()
        {
            bool isEndgame = UpgradeManager.Instance != null && UpgradeManager.Instance.IsEndgameMaxed;
            if (isEndgame && RunSaveManager.HasInstance && RunSaveManager.Instance.postMaxDaysSurvived >= 3 && !RunSaveManager.Instance.finalPhoneEncounterDone)
            {
                if (climacticCall != null && !string.IsNullOrEmpty(climacticCall.id))
                {
                    return climacticCall;
                }
                return GetDefaultClimacticCall();
            }

            if (calls == null || calls.Count == 0)
            {
                PopulateDefaultDeck();
            }
            ApplyDesignDocCallOverrides();

            StoryCardData chosen = calls[currentCallIndex % calls.Count];
            currentCallIndex++;
            return chosen;
        }

        public void ResetDeck()
        {
            currentCallIndex = 0;
        }

        [ContextMenu("Reset to Default Deck Templates")]
        public void PopulateDefaultDeck()
        {
            calls.Clear();

            // 1. Mom
            calls.Add(new StoryCardData
            {
                id = "card_mom",
                contactName = "MOM",
                contactRole = "Incoming Call",
                portraitSprite = null,
                narrativeText = "Hi baby, ik its been a while since you called, are you doing okay, I know this must be a really hard time for you, your boss called me that he had to fire you listen I can send you little, I hope that\u2019s enough to last you for the week. Come over sometimes, ik its hard to travel know but we miss you. Just accept the money you don\u2019t have to say anything its fine..",
                leftLabel = "DON'T ANSWER",
                leftChoicePrompt = "Don't answer \u2014 refuse the money",
                leftOutcomeText = "You didn't answer. You get no money, and the weight hits harder permanently.",
                leftDepressionDelta = 10f,
                leftPermanentDepressionGainPercent = 5f,
                leftTirednessDelta = 0f,
                leftMoneyDelta = 0f,
                leftIsPositive = false,
                rightLabel = "ACCEPT MONEY",
                rightChoicePrompt = "Accept the $50",
                rightOutcomeText = "Mom sent $50 to help get through the week.",
                rightDepressionDelta = -10f,
                rightTirednessDelta = 0f,
                rightMoneyDelta = 50f,
                rightIsPositive = true
            });

            // 2. Landlord
            calls.Add(new StoryCardData
            {
                id = "card_landlord",
                contactName = "LANDLORD (HENDERSON)",
                contactRole = "Notice of Non-Payment",
                portraitSprite = null,
                narrativeText = "Rent is overdue. Pay an advance maintenance deposit of $120 today or I'm inspecting every inch of this unit Friday morning.",
                leftLabel = "STAND GROUND",
                leftChoicePrompt = "I know my tenant rights",
                leftOutcomeText = "You refuse the unlawful pressure. Heart pounding, you protect your autonomy.",
                leftDepressionDelta = 8f,
                leftTirednessDelta = 2f,
                leftMoneyDelta = 0f,
                leftIsPositive = true,
                rightLabel = "PAY MONEY",
                rightChoicePrompt = "Here's the cash, leave me alone",
                rightOutcomeText = "Money drains from your account. The relief is brief and bitter.",
                rightDepressionDelta = -5f,
                rightTirednessDelta = 0f,
                rightMoneyDelta = -120f,
                rightIsPositive = false
            });

            // 3. Old Friend
            calls.Add(new StoryCardData
            {
                id = "card_alex",
                contactName = "ALEX (OLD FRIEND)",
                contactRole = "Social",
                portraitSprite = null,
                narrativeText = "Sup dude! Me and my boy about to go hang out at the par, get some beers maybe go fishing or some, Roll your ass down here. We haven\u2019t seen you in ages, Kevin wants to do tricks on your wheelchair whatever could that mean",
                leftLabel = "STAY INSIDE",
                leftChoicePrompt = "Can't make it, got too much to do",
                leftOutcomeText = "You stay curled in the dim room, watching the TV flicker in isolation.",
                leftDepressionDelta = 12f,
                leftTirednessDelta = 0f,
                leftMoneyDelta = 0f,
                leftIsPositive = false,
                rightLabel = "STAY INSIDE",
                rightChoicePrompt = "Can't make it, got too much to do",
                rightOutcomeText = "You stay curled in the dim room, watching the TV flicker in isolation.",
                rightDepressionDelta = 12f,
                rightTirednessDelta = 0f,
                rightMoneyDelta = 0f,
                rightIsPositive = false
            });

            // 4. Tech Support Scam
            calls.Add(new StoryCardData
            {
                id = "card_debt",
                contactName = "MICROZOF SUPPORT",
                contactRole = "Tech Support",
                portraitSprite = null,
                narrativeText = "Hello sir thiz iz microzof support calling. Yor pi ci is hakkd so yu nid to send 500$ gift kard",
                leftLabel = "DECLINE",
                leftChoicePrompt = "Hang up on the scammer",
                leftOutcomeText = "You hung up on the scammer. Not falling for that.",
                leftDepressionDelta = -5f,
                leftTirednessDelta = 0f,
                leftMoneyDelta = 0f,
                leftIsPositive = true,
                rightLabel = "SEND $500",
                rightChoicePrompt = "Send 500$ gift card",
                rightOutcomeText = "You actually sent $500 to a fake tech support scammer.",
                rightDepressionDelta = 10f,
                rightTirednessDelta = 0f,
                rightMoneyDelta = -500f,
                rightIsPositive = false
            });

            // 5. Boss Automated Dispatch
            calls.Add(new StoryCardData
            {
                id = "card_boss",
                contactName = "DISPATCH SUPERVISOR",
                contactRole = "Night Shift Work",
                portraitSprite = null,
                narrativeText = "Emergency shift opening! Need someone to haul graveyard freight for 4 hours right now. Double wage ($150 cash).",
                leftLabel = "DECLINE",
                leftChoicePrompt = "I don\u2019t even work there dumbass kept me on call",
                leftOutcomeText = "I don't even work there, dumbass kept me on call.",
                leftDepressionDelta = 0f,
                leftTirednessDelta = 0f,
                leftMoneyDelta = 0f,
                leftIsPositive = false,
                rightLabel = "ARGUE WITH BOT",
                rightChoicePrompt = "Lets argue with the automated call for fun why not",
                rightOutcomeText = "You argued with the automated call for fun. Strangely therapeutic.",
                rightDepressionDelta = -10f,
                rightTirednessDelta = 0f,
                rightMoneyDelta = 0f,
                rightIsPositive = true
            });

            // 6. Dealer
            calls.Add(new StoryCardData
            {
                id = "card_vik",
                contactName = "VIK",
                contactRole = "Blocked Number",
                portraitSprite = null,
                narrativeText = "Got fresh imported stock delivered. Heavy stuff, guarantees you forget everything for twelve hours straight. $60 special price.",
                leftLabel = "REFUSE",
                leftChoicePrompt = "Delete number, not today",
                leftOutcomeText = "Your resolve holds steady. A quiet victory over the spiral.",
                leftDepressionDelta = -12f,
                leftTirednessDelta = 0f,
                leftMoneyDelta = 0f,
                leftIsPositive = true,
                rightLabel = "BUY STOCK",
                rightChoicePrompt = "Leave it outside door",
                rightOutcomeText = "Temporary numbing at a steep cost to your mind and sanity.",
                rightDepressionDelta = 22f,
                rightTirednessDelta = 15f,
                rightMoneyDelta = -60f,
                rightIsPositive = false
            });

            climacticCall = GetDefaultClimacticCall();
        }

        private void ApplyDesignDocCallOverrides()
        {
            if (calls == null) return;
            for (int i = 0; i < calls.Count; i++)
            {
                StoryCardData c = calls[i];
                if (c == null) continue;
                switch (c.id)
                {
                    case "card_mom":
                        c.narrativeText = "Hi baby, ik its been a while since you called, are you doing okay, I know this must be a really hard time for you, your boss called me that he had to fire you listen I can send you little, I hope that\u2019s enough to last you for the week. Come over sometimes, ik its hard to travel know but we miss you. Just accept the money you don\u2019t have to say anything its fine..";
                        c.leftLabel = "DON'T ANSWER";
                        c.leftChoicePrompt = "Don't answer \u2014 refuse the money";
                        c.leftOutcomeText = "You didn't answer. You get no money, and the weight hits harder permanently.";
                        c.leftDepressionDelta = 10f;
                        c.leftPermanentDepressionGainPercent = 5f;
                        c.leftTirednessDelta = 0f;
                        c.leftMoneyDelta = 0f;
                        c.leftIsPositive = false;
                        c.rightLabel = "ACCEPT MONEY";
                        c.rightChoicePrompt = "Accept the $50";
                        c.rightOutcomeText = "Mom sent $50 to help get through the week.";
                        c.rightDepressionDelta = -10f;
                        c.rightPermanentDepressionGainPercent = 0f;
                        c.rightTirednessDelta = 0f;
                        c.rightMoneyDelta = 50f;
                        c.rightIsPositive = true;
                        break;

                    case "card_alex":
                        c.narrativeText = "Sup dude! Me and my boy about to go hang out at the par, get some beers maybe go fishing or some, Roll your ass down here. We haven\u2019t seen you in ages, Kevin wants to do tricks on your wheelchair whatever could that mean";
                        c.leftLabel = "STAY INSIDE";
                        c.leftChoicePrompt = "Can't make it, got too much to do";
                        c.leftOutcomeText = "You stay curled in the dim room, watching the TV flicker in isolation.";
                        c.leftDepressionDelta = 12f;
                        c.leftTirednessDelta = 0f;
                        c.leftMoneyDelta = 0f;
                        c.leftIsPositive = false;
                        c.rightLabel = "STAY INSIDE";
                        c.rightChoicePrompt = "Can't make it, got too much to do";
                        c.rightOutcomeText = "You stay curled in the dim room, watching the TV flicker in isolation.";
                        c.rightDepressionDelta = 12f;
                        c.rightTirednessDelta = 0f;
                        c.rightMoneyDelta = 0f;
                        c.rightIsPositive = false;
                        break;

                    case "card_debt":
                        c.contactName = "MICROZOF SUPPORT";
                        c.contactRole = "Tech Support";
                        c.narrativeText = "Hello sir thiz iz microzof support calling. Yor pi ci is hakkd so yu nid to send 500$ gift kard";
                        c.leftLabel = "DECLINE";
                        c.leftChoicePrompt = "Hang up on the scammer";
                        c.leftOutcomeText = "You hung up on the scammer. Not falling for that.";
                        c.leftDepressionDelta = -5f;
                        c.leftTirednessDelta = 0f;
                        c.leftMoneyDelta = 0f;
                        c.leftIsPositive = true;
                        c.rightLabel = "SEND $500";
                        c.rightChoicePrompt = "Send 500$ gift card";
                        c.rightOutcomeText = "You actually sent $500 to a fake tech support scammer.";
                        c.rightDepressionDelta = 10f;
                        c.rightTirednessDelta = 0f;
                        c.rightMoneyDelta = -500f;
                        c.rightIsPositive = false;
                        break;

                    case "card_boss":
                        c.leftLabel = "DECLINE";
                        c.leftChoicePrompt = "I don\u2019t even work there dumbass kept me on call";
                        c.leftOutcomeText = "I don't even work there, dumbass kept me on call.";
                        c.leftDepressionDelta = 0f;
                        c.leftTirednessDelta = 0f;
                        c.leftMoneyDelta = 0f;
                        c.leftIsPositive = false;
                        c.rightLabel = "ARGUE WITH BOT";
                        c.rightChoicePrompt = "Lets argue with the automated call for fun why not";
                        c.rightOutcomeText = "You argued with the automated call for fun. Strangely therapeutic.";
                        c.rightDepressionDelta = -10f;
                        c.rightTirednessDelta = 0f;
                        c.rightMoneyDelta = 0f;
                        c.rightIsPositive = true;
                        break;
                }
            }
        }

        private StoryCardData GetDefaultClimacticCall()
        {
            bool isHopeful = RunSaveManager.HasInstance && RunSaveManager.Instance.positiveSecretCounter >= RunSaveManager.Instance.negativeSecretCounter;
            return new StoryCardData
            {
                id = "card_climactic_day3",
                contactName = isHopeful ? "A VOICE THROUGH THE WIRE" : "THE SCREENS ECHO",
                contactRole = isHopeful ? "A Familiar Call" : "Electric Static",
                portraitSprite = null,
                narrativeText = isHopeful
                    ? "The static calms to a gentle hum. A voice you thought you lost whispers: 'You fought through the suffocating haze. The TV screen does not have to be your whole world. Will you reach out and step into tomorrow?'"
                    : "The receiver shrieks with harsh electrical interference: 'You maxed every disc, fed every machine, yet here you stay in the dark. Are you ready to let the screen consume you?'",
                leftLabel = "GIVE UP",
                leftChoicePrompt = "Surrender to the dark",
                leftOutcomeText = "You pull the wire from the wall. The silence of the apartment presses down heavily upon your shoulders.",
                leftDepressionDelta = 40f,
                leftTirednessDelta = 20f,
                leftMoneyDelta = 0f,
                leftIsPositive = false,

                rightLabel = "REACH OUT",
                rightChoicePrompt = "Choose to step outside",
                rightOutcomeText = "A warm tear breaks through the numbness. The weight on your chest dissolves. The cycle is broken.",
                rightDepressionDelta = -40f,
                rightTirednessDelta = -15f,
                rightMoneyDelta = 0f,
                rightIsPositive = true
            };
        }
    }
}
