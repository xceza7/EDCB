using EpgTimer;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;

namespace EdcbLogMcp
{
    /// <summary>
    /// 今ある予約の、有効/無効の切り替えと削除。1回に1件だけ。
    /// サーバーは、録画中の予約でも受け付けて、録画を止めてしまうので、録画中のものはここで断る。
    /// </summary>
    [McpServerToolType]
    public sealed class ReserveChangeTools
    {
        /// <summary>録画の開始まで、この秒数を切った予約は、録画中とみなす(確認と実行の間に、録画が始まらないように)</summary>
        const int GuardSeconds = 60;

        const string TitleDescription = "予約の番組名(reserve_list の title)。取り違えを防ぐため、予約の番組名と違う時は、何もしない";

        readonly SrvConnection _srv;

        public ReserveChangeTools(SrvConnection srv) { _srv = srv; }

        [McpServerTool(Name = "reserve_set_enabled", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description("今ある予約1件を、「無効」(予約一覧に残るが、録画されない)にする、または「有効」に戻す。ほかの録画設定は変えない。" +
                     "「この予約を無効にして」「有効に戻して」と頼まれた時だけ使う。apply=false(既定)は、変更せずに、対象の予約を返す。対象を利用者に見せ、了承を得てから、apply=true で実行する。" +
                     "録画中の予約は、無効にすると録画が止まるので、受け付けない。" +
                     "結果の warning があれば、必ず利用者に伝える(チューナー不足で録画できない等)。affected があれば、有効に戻したためにチューナーが足りなくなった、ほかの予約なので、必ず伝え、どちらを録画するかを尋ねる。まだ予約していない番組を、無効で登録するには、program_reserve か search_log_reserve を disabled=true で使う。")]
        public string ReserveSetEnabled(
            [Description("予約のID(reserve_list の id)")] uint reserveId,
            [Description(TitleDescription)] string title,
            [Description("false で無効にする。true で有効に戻す")] bool enabled,
            [Description("true で実行する。既定 false は対象の確認だけ")] bool apply = false)
        {
            try
            {
                CtrlCmdUtil cmd = _srv.Create();
                ReserveData reserve = Find(cmd, reserveId, title);
                if (reserve.RecSetting.IsEnable == enabled)
                {
                    return Out.Json(new { changed = false, alreadySet = true, reserve = Describe(reserve), warning = enabled ? ReserveTools.Warning(reserve) : null });
                }
                if (enabled && reserve.StartTime.AddSeconds(reserve.DurationSecond) < DateTime.Now) { return Out.Error("放送が終わっています。変更していません。"); }
                if (!enabled) { RejectIfRecording(cmd, reserve, "無効にする"); }
                string mayDisable = enabled ? WarnIfServerMayDisable(cmd, reserve) : null;
                if (!apply) { return Out.Json(new { changed = false, apply, enabled, reserve = Describe(reserve), warning = mayDisable }); }

                List<ReserveData> before = ReserveListTools.EnumReserve(cmd);
                reserve.RecSetting.IsEnable = enabled;
                ErrCode err = cmd.SendChgReserve(new List<ReserveData> { reserve });
                if (err != ErrCode.CMD_SUCCESS) { return Out.Error("予約の変更に失敗しました: " + err); }

                List<ReserveData> list = ReserveListTools.EnumReserve(cmd);
                ReserveData after = list.FirstOrDefault(r => r.ReserveID == reserveId);
                if (after == null || after.RecSetting.IsEnable != enabled)
                {
                    return Out.Error("予約の変更は受け付けられましたが、予約一覧では変わっていません。EpgTimer で確認してください。");
                }
                // サーバーの設定によっては、無効にした時に、録画モードが「指定サービスのみ」に変わる
                bool settingChanged = Out.Json(ReserveTools.Settings(reserve.RecSetting)) != Out.Json(ReserveTools.Settings(after.RecSetting));
                return Out.Json(new
                {
                    changed = true,
                    reserve = Describe(after),
                    warning = enabled ? NullIfEmpty(string.Join(" ", new[] { ReserveTools.Warning(after), mayDisable }.Where(s => s != null))) : null,
                    affected = ReserveTools.Affected(before, list, reserveId),
                    settingChanged = settingChanged ? "サーバーの設定により、録画設定の一部も変わりました(recSetting が、変更後の内容)。" : null,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "reserve_delete", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description("今ある予約1件を削除する。元に戻せない(もう一度予約し直すことになる)ので、「この予約を消して」「削除して」と頼まれた時だけ使う。「録画しないで」のように、削除とは言われていない時は、reserve_set_enabled で無効にすることを勧める。" +
                     "apply=false(既定)は、削除せずに、対象の予約を返す。対象を利用者に見せ、了承を得てから、apply=true で実行する。" +
                     "録画中の予約は、削除すると録画が止まるので、受け付けない。自動予約登録の条件に合う予約も、消してもサーバーが作り直すので、受け付けない(無効にするよう案内する)。" +
                     "結果の reserve は、削除した予約の内容。入れ直す時は、その programId と title を program_reserve に渡す(録画設定は、録画プリセットのものになる)。")]
        public string ReserveDelete(
            [Description("予約のID(reserve_list の id)")] uint reserveId,
            [Description(TitleDescription)] string title,
            [Description("true で削除する。既定 false は対象の確認だけ")] bool apply = false)
        {
            try
            {
                CtrlCmdUtil cmd = _srv.Create();
                ReserveData reserve = Find(cmd, reserveId, title);
                RejectIfRecording(cmd, reserve, "削除する");
                string rule = FindRuleToRecreate(cmd, reserve);
                if (rule != null)
                {
                    return Out.Error("この予約は、自動予約登録「" + rule + "」の条件に合うので、消しても、サーバーが作り直します。削除していません。" +
                                     (reserve.RecSetting.IsEnable ? "録画しないなら、reserve_set_enabled で無効にしてください。" : "この予約は、既に無効なので、録画されません。"));
                }
                if (!apply) { return Out.Json(new { deleted = false, apply, reserve = Describe(reserve) }); }

                ErrCode err = cmd.SendDelReserve(new List<uint> { reserveId });
                if (err != ErrCode.CMD_SUCCESS) { return Out.Error("予約の削除に失敗しました: " + err); }
                if (ReserveListTools.EnumReserve(cmd).Any(r => r.ReserveID == reserveId))
                {
                    return Out.Error("予約の削除は受け付けられましたが、予約一覧に残っています。EpgTimer で確認してください。");
                }
                return Out.Json(new { deleted = true, reserve = Describe(reserve) });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        static ReserveData Find(CtrlCmdUtil cmd, uint reserveId, string title)
        {
            ReserveData reserve = ReserveListTools.EnumReserve(cmd).FirstOrDefault(r => r.ReserveID == reserveId);
            if (reserve == null) { throw new InvalidOperationException("ID " + reserveId + " の予約はありません。録画が終わったか、削除されています。reserve_list で確かめてください。"); }
            if (!ReserveTools.IsSameTitle(reserve.Title, title))
            {
                throw new InvalidOperationException("ID " + reserveId + " の予約は、番組名が違います。指定: 「" + title + "」 / 予約: 「" + reserve.Title + "」。何も変更していません。");
            }
            return reserve;
        }

        static void RejectIfRecording(CtrlCmdUtil cmd, ReserveData reserve, string action)
        {
            if (!reserve.RecSetting.IsEnable) { return; }
            int margin = reserve.RecSetting.UseMargineFlag != 0 ? reserve.RecSetting.StartMargine : SrvConnection.LoadStartMargin(cmd);
            if (reserve.StartTime.AddSeconds(-Math.Max(0, margin) - GuardSeconds) <= DateTime.Now)
            {
                throw new InvalidOperationException("録画中か、間もなく録画が始まる予約です。" + action + "と録画が止まるので、変更していません。止めてよければ、EpgTimer で操作してください。");
            }
        }

        /// <summary>この予約を消した時に、作り直す自動予約登録の名前。無ければ null</summary>
        static string FindRuleToRecreate(CtrlCmdUtil cmd, ReserveData reserve)
        {
            // サーバーが自動で予約するのは、これから始まる番組だけ
            if (reserve.StartTime < DateTime.Now) { return null; }

            if (!ReserveListTools.IsEpgReserve(reserve))
            {
                var programRules = new List<ManualAutoAddData>();
                ReserveListTools.Check(cmd.SendEnumManualAdd(ref programRules), "プログラム自動予約登録");
                string title = programRules.Where(r => r.keyDisabledFlag == 0 && ReserveListTools.IsMadeBy(reserve, r)).Select(r => r.title).FirstOrDefault();
                if (title != null) { return title; }
            }

            ulong? key = KeywordEventKey(reserve);
            if (key == null) { return null; }
            if (!TryFindKeywordRule(cmd, key.Value, r => true, out string keyword))
            {
                throw new InvalidOperationException("自動予約登録の条件に合う予約かを、確かめられませんでした(サーバーが番組表を読み込み中のことがあります)。削除していません。");
            }
            return keyword;
        }

        /// <summary>有効に戻しても、サーバーがまた無効にすることがある予約(「録画済みなら無効」の自動予約登録に当たる)なら、その警告</summary>
        static string WarnIfServerMayDisable(CtrlCmdUtil cmd, ReserveData reserve)
        {
            // サーバーが無効にするのは、自動予約登録で作られた予約だけ
            if (!ReserveListTools.IsEpgReserve(reserve) || !reserve.Comment.StartsWith("EPG自動予約", StringComparison.Ordinal)) { return null; }
            if (!TryFindKeywordRule(cmd, ReserveListTools.EventKey(reserve), r => r.chkRecEnd != 0, out string keyword))
            {
                return "自動予約登録の「録画済みなら無効」に当たるかを、確かめられませんでした。";
            }
            return keyword == null ? null :
                "自動予約登録「" + keyword + "」に「録画済みなら無効」の設定があるので、同じ番組名の録画があると、番組表の更新の時に、サーバーがまた無効にします。";
        }

        /// <summary>自動予約登録の条件と照合する、番組のイベント。無ければ null</summary>
        static ulong? KeywordEventKey(ReserveData r)
        {
            if (ReserveListTools.IsEpgReserve(r)) { return ReserveListTools.EventKey(r); }
            // キーワード予約をプログラム予約に変えたものは、サーバーがコメントに残した、元のイベントIDで照合する
            Match m = Regex.Match(r.Comment, @"^EPG自動予約(\([^)]*\))?#(\d+)");
            return m.Success && ushort.TryParse(m.Groups[2].Value, out ushort eid) ?
                ReserveListTools.ServiceKey(r.OriginalNetworkID, r.TransportStreamID, r.ServiceID) << 16 | eid : (ulong?)null;
        }

        /// <summary>番組に当たる、有効なキーワード自動予約登録を探す(無ければ keyword が null)。サーバーで検索できなければ false</summary>
        static bool TryFindKeywordRule(CtrlCmdUtil cmd, ulong key, Func<EpgSearchKeyInfo, bool> filter, out string keyword)
        {
            keyword = null;
            var rules = new List<EpgAutoAddData>();
            ReserveListTools.Check(cmd.SendEnumEpgAutoAdd(ref rules), "キーワード自動予約登録");
            rules = rules.Where(r => r.searchInfo.keyDisabledFlag == 0 && filter(r.searchInfo)).ToList();
            List<List<EpgEventInfo>> hits = ReserveListTools.Search(cmd, rules);
            if (hits == null) { return false; }
            for (int i = 0; i < rules.Count; i++)
            {
                if (hits[i].Any(e => ReserveListTools.EventKey(e) == key || ReserveListTools.SharedEventKeys(e).Contains(key)))
                {
                    keyword = rules[i].searchInfo.andKey;
                    return true;
                }
            }
            return true;
        }

        static string NullIfEmpty(string text) { return text.Length == 0 ? null : text; }

        static object Describe(ReserveData r)
        {
            return new
            {
                id = r.ReserveID,
                start = Out.Time(r.StartTime),
                durationMinutes = r.DurationSecond / 60,
                title = r.Title,
                station = r.StationName,
                enabled = r.RecSetting.IsEnable,
                kind = ReserveListTools.Kind(r),
                programId = ReserveListTools.IsEpgReserve(r) ? new ProgramId(r.OriginalNetworkID, r.TransportStreamID, r.ServiceID, r.EventID).ToString() : null,
                recSetting = ReserveTools.Settings(r.RecSetting),
            };
        }
    }
}
