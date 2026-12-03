using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CatchAR
{
    public sealed class CatchHud : MonoBehaviour
    {
        public GameObject playHud, result, placement, countdown;
        public TMP_Text score, countdownText, resultScore, placementText, menuNotice;
        public TMP_Text elapsedText, resultHeading, resultRecord;
        public UnityEngine.UI.Slider timeSlider;
        public Graphic timerFill;
        public Image countdownRays, recordPlate;
        public RectTransform timerRow, clockIcon, scoreRect, safeArea, resultStack, placementStack, effects;
        public UnityEngine.UI.Button replayButton, menuButton, placeButton;
        public CatchUiEffects feedback;
        public GameObject noticePlate, elapsedPlate;
        public GameObject modes, scanHud;
        public RectTransform modeStack, scanControls, scanInfo;
        public TMP_Text scanStatus, scanCounts, scanSource, scanPauseCaption;
        public UnityEngine.UI.Slider scanProgress;
        public UnityEngine.UI.Button fallingModeButton, scanModeButton, scanPauseButton, scanResetButton, scanBackButton;
        public Sprite surfaceButtonPanel;
        CatchGame game;
        ResultButton replayStyle, menuStyle;
        int previousScore = -1, lastSecond = -1, countdownValue = -1;
        float shownScore, scoreFrom, scoreAge = 1, tickAge = 1, noticeUntil, resultAge;
        bool resultWasVisible, recordBurstPlayed;

        public void Bind(CatchGame owner)
        {
            game = owner;
            replayStyle = new ResultButton(replayButton);
            menuStyle = new ResultButton(menuButton);
            BindButton(fallingModeButton, game.SelectFallingMode);
            BindButton(scanModeButton, game.SelectRoomScanMode);
            BindButton(scanPauseButton, game.scanner.TogglePause);
            BindButton(scanResetButton, game.scanner.ResetScan);
            BindButton(scanBackButton, game.ReturnToMenu);
            BindButton(replayButton, game.Restart);
            BindButton(menuButton, game.ReturnToMenu);
            BindButton(placeButton, game.PlaceArena);
        }

        void BindButton(Button button, UnityAction action)
        {
            button.onClick.AddListener(() =>
            {
                game.sounds?.Button();
                action();
            });
        }

        public void Refresh(float phaseTime)
        {
            if (game == null) return;
            bool playing = game.Phase == GamePhase.Playing;
            bool surface = game.IsSurfaceMode;
            modes.SetActive(game.Phase == GamePhase.ModeSelection);
            scanHud.SetActive(game.Phase == GamePhase.Scanning);
            if (game.Phase == GamePhase.Scanning) RefreshScan();
            playHud.SetActive(playing || game.Phase == GamePhase.Countdown);
            bool showResult = game.Phase == GamePhase.Result;
            result.SetActive(showResult);
            placement.SetActive(game.Phase == GamePhase.Placing);
            RefreshCountdown(phaseTime, playing);
            if (previousScore != game.Score)
            {
                scoreFrom = shownScore;
                scoreAge = game.Score > previousScore && previousScore >= 0 ? 0 : 1;
                previousScore = game.Score;
            }
            scoreAge += Time.unscaledDeltaTime;
            shownScore = Mathf.Lerp(scoreFrom, game.Score, Mathf.SmoothStep(0, 1, scoreAge / .28f));
            score.SetText(Mathf.RoundToInt(shownScore).ToString() + (surface ? " / 10" : ""));
            (elapsedPlate != null ? elapsedPlate : elapsedText.gameObject).SetActive(surface);
            elapsedText.text = FormatElapsed(game.Elapsed);
            float punch = Mathf.Sin(Mathf.Min(1, scoreAge / .42f) * Mathf.PI) * Mathf.Exp(-scoreAge * 4);
            scoreRect.localScale = new Vector3(1 + .46f * punch, 1 + .70f * punch, 1);
            scoreRect.localRotation = Quaternion.Euler(0, 0, -8 * punch);
            score.color = Color.Lerp(WarmPalette.Cream, WarmPalette.Orange, punch * 2);
            float ratio = surface ? (float)game.Caught / CatchGame.SurfaceCatchGoal : Mathf.Clamp01(game.Remaining / game.roundDuration);
            timeSlider.SetValueWithoutNotify(ratio);
            int second = surface ? Mathf.FloorToInt(game.Elapsed) : Mathf.CeilToInt(game.Remaining);
            if (second != lastSecond) { lastSecond = second; tickAge = 0; }
            tickAge += Time.unscaledDeltaTime;
            bool urgent = playing && !surface && game.Remaining <= 10;
            float tick = playing ? Mathf.Exp(-tickAge * 9) : 0;
            float shake = urgent ? Mathf.Sin(Time.unscaledTime * 24) * 5 : Mathf.Sin(tickAge * 18) * tick * 9;
            clockIcon.localRotation = Quaternion.Euler(0, 0, shake);
            clockIcon.localScale = Vector3.one * (1 + tick * (urgent ? .16f : .07f));
            timerRow.localScale = Vector3.one * (1 + (urgent ? .018f * Mathf.Sin(Time.unscaledTime * 12) : .006f * tick));
            timerFill.color = urgent ? Color.Lerp(WarmPalette.Red, WarmPalette.Orange, .5f + .5f * Mathf.Sin(Time.unscaledTime * 8))
                : Color.Lerp(WarmPalette.Orange, WarmPalette.Peach, ratio);
            var notice = noticePlate != null ? noticePlate : menuNotice.gameObject;
            notice.SetActive(Time.unscaledTime < noticeUntil);
            if (showResult)
            {
                if (!resultWasVisible)
                {
                    resultAge = 0;
                    recordBurstPlayed = false;
                    if (surfaceButtonPanel != null)
                    {
                        var panel = surface ? surfaceButtonPanel : null;
                        replayStyle.Apply(panel, "Ещё раз");
                        menuStyle.Apply(panel, "В меню");
                    }
                    resultHeading.text = surface ? "Все 10 в кармане!\nТвоё время" : "Всё, отлов окончен!\nОчки за раунд";
                    resultScore.text = surface ? FormatElapsed(game.Elapsed) : game.Score.ToString();
                    ShowRecord(surface);
                    feedback?.Finish(resultStack, surface || game.Caught > 0);
                }
                resultAge += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(resultAge / .45f) - 1;
                float overshoot = 1 + 2.7f * t * t * t + 1.7f * t * t;
                resultStack.localScale = Vector3.one * Mathf.LerpUnclamped(.72f, 1, overshoot);
                if (game.NewRecord && recordPlate != null) AnimateRecord();
            }
            else resultStack.localScale = Vector3.one;
            resultWasVisible = showResult;
        }

        void ShowRecord(bool surface)
        {
            if (recordPlate == null) return;
            int best = surface ? game.BestSurfaceTime : game.Best;
            string value = best == 0 ? "—" : surface ? FormatHundredths(best) : best.ToString();
            resultRecord.text = (game.NewRecord ? "НОВЫЙ РЕКОРД!  " : "Рекорд: ") + value;
            resultRecord.color = game.NewRecord ? WarmPalette.Ink : WarmPalette.Cream;
            recordPlate.color = game.NewRecord ? WarmPalette.Peach : WarmPalette.Ink;
            recordPlate.rectTransform.localScale = Vector3.one;
            recordPlate.rectTransform.localRotation = Quaternion.identity;
        }

        void AnimateRecord()
        {
            const float delay = .24f;
            float age = Mathf.Max(0, resultAge - delay);
            if (!recordBurstPlayed && resultAge >= delay)
            {
                recordBurstPlayed = true;
                feedback?.Record(recordPlate.rectTransform);
            }

            float t = Mathf.Clamp01(age / .55f) - 1;
            float spring = 1 + 3.2f * t * t * t + 2.2f * t * t;
            recordPlate.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(.74f, 1f, spring);
            recordPlate.rectTransform.localRotation = Quaternion.Euler(0, 0, -6f * Mathf.Sin(age * 19) * Mathf.Exp(-age * 6));
            recordPlate.color = Color.Lerp(WarmPalette.Peach, WarmPalette.Cream, Mathf.Sin(Mathf.Clamp01(age / .8f) * Mathf.PI));
        }

        void RefreshCountdown(float phaseTime, bool playing)
        {
            bool launch = playing && phaseTime < .48f;
            bool visible = launch || game.Phase == GamePhase.Countdown;
            countdown.SetActive(visible);
            if (!visible) return;

            int value = launch ? 0 : Mathf.Max(1, 3 - Mathf.FloorToInt(phaseTime));
            if (value != countdownValue)
            {
                countdownValue = value;
                countdownText.SetText(launch ? "ЛОВИ!" : value.ToString());
                countdownText.fontSizeMax = launch ? 172 : 288;
            }

            float beat = phaseTime % 1;
            float progress = Mathf.Clamp01(beat / .31f) - 1;
            float spring = 1 + 2.9f * progress * progress * progress + 1.9f * progress * progress;
            float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(launch ? .27f : .72f, launch ? .48f : 1f, beat));
            float tilt = (value == 2 ? 1 : -1) * 13f * Mathf.Exp(-beat * 9f);
            var number = countdownText.rectTransform;
            number.localScale = Vector3.one * (Mathf.LerpUnclamped(.49f, 1, spring) * Mathf.Lerp(.89f, 1, fade));
            number.localRotation = Quaternion.Euler(0, 0, tilt);
            Color ink = value == 2 ? WarmPalette.Orange : WarmPalette.Cream;
            ink.a = fade;
            countdownText.color = ink;

            if (countdownRays == null) return;
            float burst = Mathf.Clamp01(beat / .58f);
            var rays = countdownRays.rectTransform;
            rays.localScale = Vector3.one * Mathf.Lerp(.57f, 1.74f, 1 - (1 - burst) * (1 - burst));
            rays.localRotation = Quaternion.Euler(0, 0, tilt + (value == 2 ? -7 : 7));
            Color accent = value == 2 ? WarmPalette.Cream : WarmPalette.Peach;
            accent.a = Mathf.Sin(burst * Mathf.PI) * .92f;
            countdownRays.color = accent;
        }

        public static int ElapsedHundredths(float seconds) => Mathf.FloorToInt(Mathf.Max(0, seconds) * 100);
        public static string FormatElapsed(float seconds) => FormatHundredths(ElapsedHundredths(seconds));
        static string FormatHundredths(int time) =>
            (time / 6000).ToString("00") + ":" + (time / 100 % 60).ToString("00") + "." + (time % 100).ToString("00");

        void LateUpdate()
        {
            if (safeArea == null) return;
            float width = safeArea.rect.width;
            timerRow.sizeDelta = new Vector2(Mathf.Min(840, width - 64), 80);
            float buttonWidth = Mathf.Min(660, Mathf.Min(width * .82f, safeArea.rect.height * .78f));
            resultStack.sizeDelta = new Vector2(buttonWidth, buttonWidth * 1.12f);
            placementStack.sizeDelta = new Vector2(Mathf.Min(760, width * .9f), 340);
            scanControls.sizeDelta = new Vector2(Mathf.Min(800, width * .92f), 190);
            scanInfo.sizeDelta = new Vector2(Mathf.Min(840, width - 64), 196);
        }

        void RefreshScan()
        {
            var scan = game.scanner;
            if (scanProgress != null) scanProgress.SetValueWithoutNotify(scan.Progress);
            scanStatus.text = "Сканирование игровой области\nМедленно наведи камеру на пол и столы.";
            scanPauseCaption.text = scan.IsComplete ? "Готово!" : scan.IsPaused ? "Продолжить" : "Пауза";
            scanPauseButton.interactable = !scan.IsComplete && (scan.IsPaused || (scan.Count > 0 && scan.IsTracking));
        }

        public void SetPlacement(bool found, bool takingLong)
        {
            placementText.text = found ? "Метка на полу?\nЖми «Сюда!» — начнётся отлов." : takingLong
                ? "Пол не видно\nНаведи камеру на освещённый участок пола с заметным рисунком."
                : "Дурачкам нужна посадка.\nНаведи камеру на пол и медленно подвигай телефоном.";
            placeButton.interactable = found;
        }

        public void ShowMenuNotice(string text)
        {
            menuNotice.text = text;
            noticeUntil = Time.unscaledTime + 7;
        }

        public void SetModeButtonsEnabled(bool enabled)
        {
            fallingModeButton.interactable = enabled;
            scanModeButton.interactable = enabled;
        }

        public void ShowCatchEffect(Vector2? screenPoint, int points, bool special)
        {
            if (feedback == null) return;
            if (screenPoint.HasValue) feedback.Catch(screenPoint.Value, points, special);
            feedback.Score(scoreRect, special);
        }

        readonly struct ResultButton
        {
            readonly Image image;
            readonly TMP_Text caption;
            readonly string originalLabel;
            readonly float originalMinimum;
            readonly TextWrappingModes originalWrapping;

            public ResultButton(Button button)
            {
                image = button.image;
                caption = button.GetComponentInChildren<TMP_Text>(true);
                originalLabel = caption.text;
                originalMinimum = caption.fontSizeMin;
                originalWrapping = caption.textWrappingMode;
            }

            public void Apply(Sprite panel, string label)
            {
                image.overrideSprite = panel;
                image.type = panel != null ? Image.Type.Sliced : Image.Type.Simple;
                caption.fontSizeMin = panel != null ? 18 : originalMinimum;
                caption.textWrappingMode = panel != null ? TextWrappingModes.NoWrap : originalWrapping;
                caption.text = panel != null ? label : originalLabel;
            }
        }
    }
}
