# 視知覺模式浮窗｜資料來源與展間設計

查閱日期為 2026 年 12 月 13 日。編號對應 [DefectSelectScene](Assets/Scenes/DefectSelectScene.unity) 的模式 ID。各按鈕的文案放在 `DefectButtonInfoTrigger` 的 `Info Data` 欄位。

每節第一段可查證知覺機制或可能的主觀感受。第二段說明展間如何呈現。遊戲只示範部分經驗，不能用來評估視力、診斷疾病或推斷一個人的實際感受。

## 0　正常視覺

光線穿過眼睛時如同針孔成像，在視網膜上投影出上下左右顛倒的二維平面影像；雙眼訊號經視神經在視交叉部分交叉後匯入大腦視覺皮質，可查閱 [StatPearls《Neuroanatomy, Visual Pathway》(NBK553189 / PMID: 31985982)](https://www.ncbi.nlm.nih.gov/books/NBK553189/)。大腦視覺皮質透過雙眼神經元整合左右眼視差計算三維深度，可查閱 [Parker (2007)《Binocular depth perception and the cerebral cortex》(Nature Reviews Neuroscience, PMID: 17453018)](https://pubmed.ncbi.nlm.nih.gov/17453018/)。雙眼視差與單眼遮擋線索亦可對照 [OpenStax《Psychology 2e》第 5.3 節 Vision](https://openstax.org/books/psychology-2e/pages/5-3-vision) 的「Depth Perception」（binocular disparity 與 interposition）。

**展間觀察**　平面螢幕可看門框遮住了哪些景物。雙眼 VR 模式另可輪流閉上一隻眼，比較門框與背景的相對位置，體會大腦如何整合兩眼視差。本節於 2026 年 12 月 24 日更新。

## 1　紅綠色盲

人類色覺源自視網膜三種視錐細胞對不同波長可見光的吸收光譜差異（S 藍約 420 nm、M 綠約 530 nm、L 紅約 560 nm；M 與 L 波峰原本即相當接近），大腦透過比較三類訊號辨識顏色，可查閱 [StatPearls《Physiology, Color Perception》(NBK544355 / PMID: 31335075)](https://www.ncbi.nlm.nih.gov/books/NBK544355/)。紅綠色盲屬 X 染色體隱性遺傳，在北歐血統族群中約每 12 位男性有 1 位（約 8%）、每 200 位女性有 1 位（約 0.5%），可對照 [美國國家醫學圖書館 MedlinePlus Genetics《Color vision deficiency》](https://medlineplus.gov/genetics/condition/color-vision-deficiency/) 與 [美國國家眼科研究所（NEI）《Types of Color Vision Deficiency》](https://www.nei.nih.gov/eye-health-information/eye-conditions-and-diseases/color-blindness/types-color-vision-deficiency)（其中以綠色弱 deuteranomaly 最常見）。

**展間觀察與圖表**　教室的座位提示提到紅色筆記本與綠色螢光筆。遊戲用調色模擬部分顏色難以分辨的情境，邀請玩家改看明暗、形狀和位置。浮窗媒體另附展演自製之繁體中文光譜示意圖（[colorblind_cone_spectrum.png](Assets/Gameassests/images/colorblind_cone_spectrum.png)，參考 Stockman & Sharpe 2000 視錐細胞光譜靈敏度曲線與公有領域示意結構繪製）。本節於 2026 年 12 月 24 日更新。

## 2　近視

近視最常見原因為眼軸過長（或角膜／水晶體屈光過強），使遠方平行光線在抵達視網膜前即提早聚焦，到達視網膜時已散開成模糊光斑，造成遠模糊、近清楚，可查閱 [StatPearls《Myopia》(NBK580529 / PMID: 35593836)](https://www.ncbi.nlm.nih.gov/books/NBK580529/) 與 [NEI《Nearsightedness (Myopia)》](https://www.nei.nih.gov/learn/eye-health/eye-conditions-and-diseases/nearsightedness-myopia)。全球趨勢推估至 2050 年近一半人口將有近視，見 [Holden et al. (2016)《Global Prevalence of Myopia and High Myopia and Temporal Trends from 2000 through 2050》(Ophthalmology, PMID: 26875007)](https://pubmed.ncbi.nlm.nih.gov/26875007/)。臺灣 1983–2017 年全國學童長期調查顯示 7 歲近視率達 25.41%、12 歲達 76.67%、15 歲高度近視達 15.36%，見 [Tsai et al. (2021)《Evolution of the Prevalence of Myopia among Taiwanese Schoolchildren》(Ophthalmology, PMID: 32679159)](https://pubmed.ncbi.nlm.nih.gov/32679159/)。

**展間觀察與圖表**　從遠處走近雕像，比較輪廓與臉部細節何時變清楚；遊戲中的距離沒有換算成實際近視度數。浮窗媒體另附展演自製之繁體中文光學對照示意圖（[myopia_focus_diagram.png](Assets/Gameassests/images/myopia_focus_diagram.png)，參考 NEI 與 StatPearls 幾何光學原理繪製）。本節於 2026 年 12 月 24 日更新。

## 3　偏頭痛的視覺先兆

偏頭痛視覺先兆源於大腦枕葉視覺皮質的「皮質擴散性抑制（cortical spreading depression, CSD）」，電波以約每分鐘 2–5 mm 緩慢擴散：波前神經短暫過度興奮引發閃爍鋸齒線或閃光，波後神經短暫抑制形成模糊暗點，見 [Charles & Baca (2013)《Cortical spreading depression and migraine》(Nature Reviews Neurology, PMID: 24042483)](https://pubmed.ncbi.nlm.nih.gov/24042483/)。約 25%–30% 偏頭痛患者會出現先兆（以視覺先兆最常見），多在 5–60 分鐘內逐漸擴大後完全消退，可發生於頭痛前、頭痛時或單獨出現，見 [StatPearls《Migraine With Aura》(NBK554611 / PMID: 32119498)](https://www.ncbi.nlm.nih.gov/books/NBK554611/)（大眾衛教另可對照 [Mayo Clinic 偏頭痛先兆說明](https://www.mayoclinic.org/diseases-conditions/migraine-with-aura/symptoms-causes/syc-20352072)）。臺灣臺北族群一年盛行率約 9.1%（女性約 14.4%、男性約 4.5%），見 [Wang et al. (2000)《Prevalence of migraine in Taipei, Taiwan》(Cephalalgia, PMID: 11075840)](https://pubmed.ncbi.nlm.nih.gov/11075840/)。

**展間觀察與圖表**　此模式選取帶有視覺先兆的情境，用閃爍遮罩干擾玩家辨認櫃檯；遮罩形狀、頻率與持續時間為遊戲設定，浮窗提醒玩家若感到不適請立即停止體驗。浮窗媒體另附展演自製之繁體中文大腦成因靜態示意圖（[migraine_aura_diagram.png](Assets/Gameassests/images/migraine_aura_diagram.png)，參考 StatPearls NBK554611 與 Charles & Baca 2013 繪製）。本節於 2026 年 12 月 24 日更新。

## 4　大麻（Cannabis）

- [衛生福利部](https://www.mohw.gov.tw/cp-4632-53091-1.html) 與 [衛福部食品藥物管理署](https://www.fda.gov.tw/TC/siteListContent.aspx?id=29296&sid=10750) 說明臺灣對大麻及四氫大麻酚（THC）的第二級毒品及管制藥品分級與健康風險。
- [StatPearls《Marijuana Toxicity》(NBK430823 / PMID: 28613573)](https://www.ncbi.nlm.nih.gov/books/NBK430823/) 說明 THC 作用於大腦皮質、海馬迴、小腦與基底核之 CB1 受體，引發感官與時間扭曲、短期記憶受損及動作協調障礙。
- [Volkow et al. (2014)《Adverse Health Effects of Marijuana Use》(New England Journal of Medicine, PMID: 24897085)](https://pubmed.ncbi.nlm.nih.gov/24897085/) 彙整急性認知／反應障礙、意外風險、依賴風險及青少年大腦發育期之長期危害。
- [Atakan et al. (2012)《The effect of cannabis on perception of time》(Curr Pharm Des, PMID: 22716134)](https://pubmed.ncbi.nlm.nih.gov/22716134/) 回顧大麻／THC 對內部時鐘與時間知覺的影響。

**展間觀察與圖表**　展演中的失焦、變形、動作減速與聲音變化均為衛教示意設計，並非人人都會出現相同反應，亦絕非鼓勵接觸非法物質。浮窗媒體另附展演自製大腦 CB1 受體影響示意圖（[cannabis_cb1_diagram.png](Assets/Gameassests/images/cannabis_cb1_diagram.png)）。本節於 2026 年 12 月 24 日更新。

## 5　遠視

遠視最常見原因為眼軸較短（或角膜／水晶體屈光力不足），使眼睛放鬆時平行光線尚未會合即抵達視網膜、虛擬焦點落在視網膜後方；雖可透過睫狀肌調節（accommodation）部分代償，但度數較高或調節力不足時遠近皆會模糊，且看近物時光線更發散而比看遠更吃力、更模糊，可查閱 [StatPearls《Hyperopia》(NBK560716 / PMID: 32809551)](https://www.ncbi.nlm.nih.gov/books/NBK560716/) 與 [NEI 屈光異常說明](https://www.nei.nih.gov/eye-health-information/eye-conditions-and-diseases/refractive-errors/types-refractive-errors)。學童盛行率隨發育正視化遞減（6 歲約 8.4%、9–14 歲約 2–3%、15 歲約 1%），見 [Castagno et al. (2014)《Hyperopia: a meta-analysis of prevalence and a review of associated factors among school-aged children》(BMC Ophthalmology, PMID: 25539893)](https://pubmed.ncbi.nlm.nih.gov/25539893/)。全球跨族群統合估計兒童約 4.6%、成人約 30.9%，見 [Hashemi et al. (2018)《Global and regional estimates of prevalence of refractive errors》(J Curr Ophthalmol, PMID: 29564404)](https://pubmed.ncbi.nlm.nih.gov/29564404/)。

**展間觀察與圖表**　從雕像旁慢慢後退並與近視模式比較。此處模擬調節力不足時的遠視情境（遠近皆糊、看近比看遠更模糊），實際清晰度因個人度數與調節力而異。浮窗媒體另附展演自製之繁體中文光學對照示意圖（[hyperopia_focus_diagram.png](Assets/Gameassests/images/hyperopia_focus_diagram.png)，參考 NEI 與 StatPearls 幾何光學原理繪製）。本節於 2026 年 12 月 24 日更新。

## 6　致幻蘑菇

[衛福部食藥署的西洛西賓資料](https://www.fda.gov.tw/TC/siteListContent.aspx?id=29201&sid=10750) 說明該物質與知覺變化的關聯。[澳洲 Alcohol and Drug Foundation](https://adf.org.au/drug-facts/psilocybin/) 列出色彩和圖案等視覺變化。[美國國家補充與整合健康中心（NCCIH）](https://www.nccih.nih.gov/health/psilocybin-for-mental-health-and-addiction-what-you-need-to-know) 說明感受因人而異，也可能出現恐懼或困惑。

**展間觀察**　請玩家記住畫中的一塊顏色，再靠線條與圖案辨認它。色相變化的節奏和殘影屬於展間設計。

## 7　運動盲

運動盲（akinetopsia）為罕見之大腦視覺運動處理受損，經典個案 L.M. 報告記錄雙側後腦受損後雖保留靜態形狀與色覺，卻無法感知連續動態（倒茶時水流看似凝結如冰川、過馬路時車流如跳格突現），見 [Zihl, von Cramon & Mai (1983)《Selective disturbance of movement vision after bilateral brain damage》(Brain, PMID: 6850272)](https://pubmed.ncbi.nlm.nih.gov/6850272/)。大腦視覺皮質功能分工及人類 V5／MT 區域專責運動處理之神經機制，見 [Zeki (1991)《Cerebral akinetopsia (visual motion blindness). A review》(Brain, PMID: 2043951)](https://pubmed.ncbi.nlm.nih.gov/2043951/)。最新系統性回顧彙整臨床個案之電影定格跳格現象與 V5／MT 運動網絡角色，見 [Browne, Krabbendam & Blom (2025)《Akinetopsia: a systematic review on visual motion blindness》(Frontiers in Neurology, PMID: 39996018)](https://www.frontiersin.org/journals/neurology/articles/10.3389/fneur.2024.1510807/full)。

**展間觀察與圖表**　玩家預測路人何時通過門框；遊戲用間隔取樣呈現動作不連續的感受。浮窗媒體另附展演自製之繁體中文大腦視覺分工示意圖（[akinetopsia_diagram.png](Assets/Gameassests/images/akinetopsia_diagram.png)，參考 Zihl et al. 1983、Zeki 1991 與 Browne et al. 2025 繪製）。本節於 2026 年 12 月 24 日更新。

## 8　黃斑部病變

黃斑部位於視網膜中央，負責閱讀文字與辨識人臉等中央細節；老年性黃斑部病變（AMD）損害中央區域但通常保留周邊視野，可能造成直線看似彎曲（視物變形）、中央模糊或中央視野缺損，可查閱 [StatPearls《Macular Degeneration》(NBK560778 / PMID: 32809613)](https://www.ncbi.nlm.nih.gov/books/NBK560778/) 與 [NEI《Age-Related Macular Degeneration (AMD)》](https://www.nei.nih.gov/eye-health-information/eye-conditions-and-diseases/age-related-macular-degeneration)（中文簡介另可對照 [亞東紀念醫院衛教文章](https://www.femh.org.tw/magazine/viewmag?ID=11123)）。阿姆斯勒方格表（Amsler grid）用於觀察中央視野直線彎曲與缺損之原理，見 [StatPearls《Amsler Grid》(NBK538141 / PMID: 30844168)](https://www.ncbi.nlm.nih.gov/books/NBK538141/)。

**展間觀察**　比較教室旁的方格線在畫面中央和邊緣的形狀。遮罩跟隨畫面中心，轉動視角是為了體驗中央和周邊的差異。遊戲中的方格表沒有醫療檢測功能。本節於 2026 年 12 月 24 日更新。

## 9　被害妄想

[臺北榮總的精神症狀衛教](https://ihealth.vghtpe.gov.tw/media/810) 舉例說明深信自己被跟蹤或監聽的經驗。[Cleveland Clinic](https://my.clevelandclinic.org/health/symptoms/paranoia) 說明被害妄想與一般猜疑的差異。[英國心理健康組織 Mind](https://www.mind.org.uk/information-support/types-of-mental-health-problems/paranoia/what-is-paranoia/) 描述日常言語可能被解讀成暗示或威脅的情境。

**展間觀察與圖表**　部分對話使用另一組字幕，引導玩家比較語氣和文字如何影響理解。字幕和配音的落差是敘事手法，並非指當事人會看見字句自動改變。浮窗媒體另附展演自製大腦警報與調節機制示意圖（[paranoia_diagram.png](Assets/Gameassests/images/paranoia_diagram.png)，參考 [Freeman (2016)《Persecutory delusions: a cognitive perspective》(The Lancet Psychiatry, PMID: 27371990)](https://pubmed.ncbi.nlm.nih.gov/27371990/) 繪製）。本節圖表於 2026 年 12 月 24 日補錄。

## 10　思覺失調症

[世界衛生組織（WHO）的思覺失調症資料](https://www.who.int/news-room/fact-sheets/detail/schizophrenia) 在「Symptoms」段落說明幻聽、幻視等可能經驗。每個人的症狀和生活經驗都有差異。

[美國國家心理衛生研究院（NIMH）](https://www.nimh.nih.gov/health/publications/schizophrenia) 說明幻聽及組織思緒、連貫表達時可能遇到的困難。依[美國 SAMHSA 的 DSM-5 準則對照表 3.22](https://www.ncbi.nlm.nih.gov/books/NBK519704/table/ch3.t22/)，幻聽屬於 A2「幻覺」。展演中「言行混亂」聚焦於 A3「語言混亂」。A4 所列的明顯混亂行為或僵直行為未在本次展演中模擬。

**展間觀察與圖表**　櫃檯女孩說出姓名時，主角同時聽見另一個聲音。玩家可請她寫下名字，再以紙條核對。主角表達時話題跳躍，玩家可以協助整理語句，或請對方分段提問。拼句是協助理解的互動設計，不能用於診斷。浮窗媒體另附展演自製大腦訊號整理與內外分辨示意圖（[schizophrenia_diagram.png](Assets/Gameassests/images/schizophrenia_diagram.png)，參考 [StatPearls《Schizophrenia》(NBK539864 / PMID: 30969686)](https://www.ncbi.nlm.nih.gov/books/NBK539864/)、NIMH 與 WHO 繪製）。

**編碼說明**　DSM-5 所列思覺失調症診斷碼為 295.90（ICD-9-CM）及 F20.9（ICD-10-CM）。A2、A3 是診斷準則 A 的項次。參見[德州大學奧斯汀分校的 DSM-5 編碼說明，第 3 點](https://sites.utexas.edu/theutopian/beth-pomeroy-on-the-dsm-5/)。本節圖表於 2026 年 12 月 24 日補錄。

## 11　里多克現象

初級視覺皮質（V1）受損後，靜止物體在受損視野中不可見，但視覺運動訊號仍可透過皮質下繞道路徑直達 V5／MT 區而被察覺，見 [Zeki & ffytche (1998)(Brain, PMID: 9549486)](https://pubmed.ncbi.nlm.nih.gov/9549486/) 與 [Arcaro et al. (2019)(Neuropsychologia, PMID: 29753019)](https://pubmed.ncbi.nlm.nih.gov/29753019/)。

**展間觀察與圖表**　以全視野灰階示意靜止與移動之差異；浮窗附展演自製大腦成因示意圖（[riddoch_diagram.png](Assets/Gameassests/images/riddoch_diagram.png)）。本節於 2026 年 12 月 24 日補錄。

## 12　同時失認症

雙側頂葉－枕葉交界整合區受損導致背側型同時失認症，患者雖保有腹側單一物件辨識能力，卻難以同時知覺多個物件或整合整體場景（如由小寫 s 組成之大寫 H），見 [Parvathaneni & Das (2023)《Simultanagnosia》(StatPearls, PMID: 31335067)](https://pubmed.ncbi.nlm.nih.gov/31335067/)、[Dalrymple et al. (2013)(Front Hum Neurosci, PMID: 23616758)](https://pubmed.ncbi.nlm.nih.gov/23616758/) 與 [Dalrymple et al. (2009)(Vision Res, PMID: 19460397)](https://pubmed.ncbi.nlm.nih.gov/19460397/)。

**展間觀察與圖表**　以物件淡入淡出示意背側型部分特徵；浮窗附展演自製大腦成因示意圖（[simultanagnosia_diagram.png](Assets/Gameassests/images/simultanagnosia_diagram.png)）。本節於 2026 年 12 月 24 日補錄。

## 13　同側偏盲

視交叉後方之視覺通路（視束、視輻射或初級視覺皮質）單側受損時，雙眼對側半邊視野同時缺損（以右側受損導致雙眼左側偏盲為例），見 [Wolberg et al. (2024)《Homonymous Hemianopia》(StatPearls, PMID: 32644355)](https://pubmed.ncbi.nlm.nih.gov/32644355/)、[Zhang et al. (2006)(Neurology, PMID: 16567710)](https://pubmed.ncbi.nlm.nih.gov/16567710/) 與 [Goodwin (2014)(Clin Ophthalmol, PMID: 25284978)](https://pubmed.ncbi.nlm.nih.gov/25284978/)。

**展間觀察與圖表**　以鏡頭方向近似注視方向，鼓勵玩家往缺損側主動轉頭掃視；浮窗附展演自製雙眼視交叉通路成因圖（[hemianopia_diagram.png](Assets/Gameassests/images/hemianopia_diagram.png)）。本節於 2026 年 12 月 24 日補錄。

## 14　麥角二乙胺（LSD）

- 衛生福利部（MOHW）／食藥署（TFDA）將麥角二乙胺（LSD）列管為第二級毒品及第二級管制藥品。
- [StatPearls《Lysergic Acid Diethylamide Toxicity》(NBK553216 / PMID: 31985997)](https://www.ncbi.nlm.nih.gov/books/NBK553216/) 說明 LSD 作用於血清素 5-HT2A 受體，引發鮮明視幻覺、時間感扭曲、恐慌混亂以及退藥後可能反覆出現的 HPPD（致幻劑持續知覺障礙）。
- [Preller et al. (2018)《Changes in global and thalamic brain connectivity in LSD-induced altered states of consciousness are attributable to the 5-HT2A receptor》(eLife, PMID: 30325301)](https://pubmed.ncbi.nlm.nih.gov/30325301/) 證實 5-HT2A 受體激活改變視丘－皮質過濾門閥（thalamic gating）。
- [Carhart-Harris et al. (2016)《Neural correlates of the LSD experience revealed by multimodal neuroimaging》(PNAS, PMID: 27140627)](https://pubmed.ncbi.nlm.nih.gov/27140627/) 證實初級視覺皮質（V1）與全腦多區出現異常廣泛的功能連線，與視覺變形與幻覺相關。

**展間觀察與圖表**　凝視走廊抽象畫並留意動態扭曲效果，若頭暈不適請立即停止體驗。浮窗媒體另附展演自製大腦 5-HT2A 與視覺連線示意圖（[lsd_5ht2a_diagram.png](Assets/Gameassests/images/lsd_5ht2a_diagram.png)）。本節於 2026 年 12 月 24 日補錄。
