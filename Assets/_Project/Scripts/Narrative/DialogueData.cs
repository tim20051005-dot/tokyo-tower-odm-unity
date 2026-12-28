using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Project.Narrative
{
    [Serializable]
    public class DialogueChoice
    {
        public string choiceText;
        public bool keepControlLockedAfterSelect;
        [NonSerialized] public List<DialogueLine> nextLines = new List<DialogueLine>();
        public UnityEvent onSelected = new UnityEvent();
        [NonSerialized] public Action onSelectedAction;

        public DialogueChoice() { }

        public DialogueChoice(string text, Action onSelect = null, bool keepLocked = false)
        {
            choiceText = text;
            onSelectedAction = onSelect;
            keepControlLockedAfterSelect = keepLocked;
        }
    }

    [Serializable]
    public class DialogueLine
    {
        public string speaker;
        [TextArea(2, 5)] public string text;
        public List<DialogueChoice> choices = new List<DialogueChoice>();
        public UnityEvent onLineStarted = new UnityEvent();
        public UnityEvent onLineFinished = new UnityEvent();
        [NonSerialized] public Action onLineStartedAction;
        [NonSerialized] public Action onLineFinishedAction;

        public DialogueLine() { }

        public DialogueLine(string speakerName, string lineText, Action onStart = null, Action onFinish = null)
        {
            speaker = speakerName;
            text = lineText;
            onLineStartedAction = onStart;
            onLineFinishedAction = onFinish;
        }
    }

    [Serializable]
    public class DialogueSequence
    {
        public bool pausePlayer = true;
        public List<DialogueLine> lines = new List<DialogueLine>();
        public UnityEvent onSequenceComplete = new UnityEvent();
        [NonSerialized] public Action onSequenceCompleteAction;
    }
}
