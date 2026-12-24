// <copyright file="PresentWeather.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Vatsim.Vatis.Profiles.AtisFormat.Nodes;

/// <summary>
/// Represents the present weather component of the ATIS format.
/// </summary>
public class PresentWeather : BaseFormat, IJsonOnDeserialized
{
    private static readonly Dictionary<string, string> s_defaultWeatherDescriptors = new()
    {
        { "+DS", "heavy duststorm" },
        { "+DZ", "heavy drizzle" },
        { "+DZPL", "heavy drizzle and ice pellets" },
        { "+DZPLRA", "heavy drizzle, ice pellets and rain" },
        { "+DZRA", "heavy drizzle and rain" },
        { "+DZRAPL", "heavy drizzle, rain and ice pellets" },
        { "+DZRASG", "heavy drizzle, rain and snow grains" },
        { "+DZRASN", "heavy drizzle, rain and snow" },
        { "+DZSG", "heavy drizzle and snow grains" },
        { "+DZSGRA", "heavy drizzle, snow grains and rain" },
        { "+DZSN", "heavy drizzle and snow" },
        { "+DZSNRA", "heavy drizzle, snow and rain" },
        { "+FC", "well-developed funnel cloud" },
        { "+FZDZ", "heavy freezing drizzle" },
        { "+FZDZRA", "heavy freezing drizzle and rain" },
        { "+FZRA", "heavy freezing rain" },
        { "+FZRADZ", "heavy freezing rain and drizzle" },
        { "+FZUP", "heavy unidentified freezing precipitation" },
        { "+FZRASN", "heavy freezing rain and snow" },
        { "+FZRAPL", "heavy freezing rain and ice pellets" },
        { "+FZRASG", "heavy freezing rain and snow grains" },
        { "+FZDZSG", "heavy freezing drizzle and snow grains" },
        { "+FZDZSN", "heavy freezing drizzle and snow" },
        { "+FZDZPL", "heavy freezing drizzle and ice pellets" },
        { "+PL", "heavy ice pellets" },
        { "+PLDZ", "heavy ice pellets and drizzle" },
        { "+PLDZRA", "heavy ice pellets, drizzle and rain" },
        { "+PLRA", "heavy ice pellets and rain" },
        { "+PLRADZ", "heavy ice pellets, rain and drizzle" },
        { "+PLRASN", "heavy ice pellets, rain and snow" },
        { "+PLSG", "heavy ice pellets and snow grains" },
        { "+PLSGSN", "heavy ice pellets, snow grains and snow" },
        { "+PLSN", "heavy ice pellets and snow" },
        { "+PLSNRA", "heavy ice pellets, snow and rain" },
        { "+PLSNSG", "heavy ice pellets, snow and snow grains" },
        { "+RA", "heavy rain" },
        { "+RADZ", "heavy rain and drizzle" },
        { "+RADZPL", "heavy rain, drizzle and ice pellets" },
        { "+RADZSG", "heavy rain, drizzle and snow grains" },
        { "+RADZSN", "heavy rain, drizzle and snow" },
        { "+RAPL", "heavy rain and ice pellets" },
        { "+RAPLDZ", "heavy rain, ice pellets and drizzle" },
        { "+RAPLSN", "heavy rain, ice pellets and snow" },
        { "+RASG", "heavy rain and snow grains" },
        { "+RASGDZ", "heavy rain, snow grains and drizzle" },
        { "+RASGSN", "heavy rain, snow grains and snow" },
        { "+RASN", "heavy rain and snow" },
        { "+RASNDZ", "heavy rain, snow and drizzle" },
        { "+RASNPL", "heavy rain, snow and ice pellets" },
        { "+RASNSG", "heavy rain, snow and snow grains" },
        { "+SG", "heavy snow grains" },
        { "+SGDZ", "heavy snow grains and drizzle" },
        { "+SGDZRA", "heavy snow grains, drizzle and rain" },
        { "+SGPL", "heavy snow grains and ice pellets" },
        { "+SGPLSN", "heavy snow grains, ice pellets and snow" },
        { "+SGRA", "heavy snow grains and rain" },
        { "+SGRADZ", "heavy snow grains, rain and drizzle" },
        { "+SGRASN", "heavy snow grains, rain and snow" },
        { "+SGSN", "heavy snow grains and snow" },
        { "+SGSNPL", "heavy snow grains, snow and ice pellets" },
        { "+SGSNRA", "heavy snow grains, snow and rain" },
        { "+SHGR", "heavy showers of hail" },
        { "+SHGRRA", "heavy showers of hail and rain" },
        { "+SHGRRASN", "heavy showers of hail, rain and snow" },
        { "+SHGRSN", "heavy showers of hail and snow" },
        { "+SHGRSNRA", "heavy showers of hail, snow and rain" },
        { "+SHGS", "heavy showers of snow pellets" },
        { "+SHGSRA", "heavy showers of snow pellets and rain" },
        { "+SHGSRASN", "heavy showers of snow pellets, rain and snow" },
        { "+SHGSSN", "heavy showers of snow pellets and snow" },
        { "+SHGSSNRA", "heavy showers of snow pellets, snow and rain" },
        { "+SHRA", "heavy showers of rain" },
        { "+SHRAGR", "heavy showers of rain and hail" },
        { "+SHRAGRSN", "heavy showers of rain, hail and snow" },
        { "+SHRAGS", "heavy showers of rain and snow pellets" },
        { "+SHRAGSSN", "heavy showers of rain, snow pellets and snow" },
        { "+SHRASN", "heavy showers of rain and snow" },
        { "+SHRASNGR", "heavy showers of rain, snow and hail" },
        { "+SHRASNGS", "heavy showers of rain, snow and snow pellets" },
        { "+SHSN", "heavy showers of snow" },
        { "+SHSNGR", "heavy showers of snow and hail" },
        { "+SHSNGRRA", "heavy showers of snow, hail and rain" },
        { "+SHSNGS", "heavy showers of snow and snow pellets" },
        { "+SHSNGSRA", "heavy showers of snow, snow pellets and rain" },
        { "+SHSNRA", "heavy showers of snow and rain" },
        { "+SHSNRAGR", "heavy showers of snow, rain and hail" },
        { "+SHSNRAGS", "heavy showers of snow, rain and snow pellets" },
        { "+SHUP", "heavy unidentified showers of precipitation" },
        { "+SN", "heavy snow" },
        { "+SNDZ", "heavy snow and drizzle" },
        { "+SNDZRA", "heavy snow, drizzle and rain" },
        { "+SNPL", "heavy snow and ice pellets" },
        { "+SNPLRA", "heavy snow, ice pellets and rain" },
        { "+SNPLSG", "heavy snow, ice pellets and snow grains" },
        { "+SNRA", "heavy snow and rain" },
        { "+SNRADZ", "heavy snow, rain and drizzle" },
        { "+SNRAPL", "heavy snow, rain and ice pellets" },
        { "+SNRASG", "heavy snow, rain and snow grains" },
        { "+SNSG", "heavy snow and snow grains" },
        { "+SNSGPL", "heavy snow, snow grains and ice pellets" },
        { "+SNSGRA", "heavy snow, snow grains and rain" },
        { "+SS", "heavy sandstorm" },
        { "+TSGR", "thunderstorm with heavy hail" },
        { "+TSGRRA", "thunderstorm with heavy hail and rain" },
        { "+TSGRRASN", "thunderstorm with heavy hail, rain and snow" },
        { "+TSGRSN", "thunderstorm with heavy hail and snow" },
        { "+TSGRSNRA", "thunderstorm with heavy hail, snow and rain" },
        { "+TSGS", "thunderstorm with heavy snow pellets" },
        { "+TSGSRA", "thunderstorm with heavy snow pellets and rain" },
        { "+TSGSRASN", "thunderstorm with heavy snow pellets, rain and snow" },
        { "+TSGSSN", "thunderstorm with heavy snow pellets and snow" },
        { "+TSGSSNRA", "thunderstorm with heavy snow pellets, snow and rain" },
        { "+TSRA", "thunderstorm with heavy rain" },
        { "+TSRAGR", "thunderstorm with heavy rain and hail" },
        { "+TSRAGRSN", "thunderstorm with heavy rain, hail and snow" },
        { "+TSRAGS", "thunderstorm with heavy rain and snow pellets" },
        { "+TSRAGSSN", "thunderstorm with heavy rain, snow pellets and snow" },
        { "+TSRASN", "thunderstorm with heavy rain and snow" },
        { "+TSRASNGR", "thunderstorm with heavy rain, snow and hail" },
        { "+TSRASNGS", "thunderstorm with heavy rain, snow and snow pellets" },
        { "+TSSN", "thunderstorm with heavy snow" },
        { "+TSSNGR", "thunderstorm with heavy snow and hail" },
        { "+TSSNGRRA", "thunderstorm with heavy snow, hail and rain" },
        { "+TSSNGS", "thunderstorm with heavy snow and snow pellets" },
        { "+TSSNGSRA", "thunderstorm with heavy snow, snow pellets and rain" },
        { "+TSSNRA", "thunderstorm with heavy snow and rain" },
        { "+TSSNRAGR", "thunderstorm with heavy snow, rain and hail" },
        { "+TSSNRAGS", "thunderstorm with heavy snow, rain and snow pellets" },
        { "+TSUP", "thunderstorm with heavy unidentified precipitation" },
        { "+UP", "heavy unidentified precipitation" },
        { "-DS", "light duststorm" },
        { "-DZ", "light drizzle" },
        { "-DZPL", "light drizzle and ice pellets" },
        { "-DZPLRA", "light drizzle, ice pellets and rain" },
        { "-DZRA", "light drizzle and rain" },
        { "-DZRAPL", "light drizzle, rain and ice pellets" },
        { "-DZRASG", "light drizzle, rain and snow grains" },
        { "-DZRASN", "light drizzle, rain and snow" },
        { "-DZSG", "light drizzle and snow grains" },
        { "-DZSGRA", "light drizzle, snow grains and rain" },
        { "-DZSN", "light drizzle and snow" },
        { "-DZSNRA", "light drizzle, snow and rain" },
        { "-FZDZ", "light freezing drizzle" },
        { "-FZDZRA", "light freezing drizzle and rain" },
        { "-FZRA", "light freezing rain" },
        { "-FZRADZ", "light freezing rain and drizzle" },
        { "-FZUP", "light unidentified freezing precipitation" },
        { "-FZRASN", "light freezing rain and snow" },
        { "-FZRAPL", "light freezing rain and ice pellets" },
        { "-FZRASG", "light freezing rain and snow grains" },
        { "-FZDZSG", "light freezing drizzle and snow grains" },
        { "-FZDZSN", "light freezing drizzle and snow" },
        { "-FZDZPL", "light freezing drizzle and ice pellets" },
        { "-PL", "light ice pellets" },
        { "-PLDZ", "light ice pellets and drizzle" },
        { "-PLDZRA", "light ice pellets, drizzle and rain" },
        { "-PLRA", "light ice pellets and rain" },
        { "-PLRADZ", "light ice pellets, rain and drizzle" },
        { "-PLRASN", "light ice pellets, rain and snow" },
        { "-PLSG", "light ice pellets and snow grains" },
        { "-PLSGSN", "light ice pellets, snow grains and snow" },
        { "-PLSN", "light ice pellets and snow" },
        { "-PLSNRA", "light ice pellets, snow and rain" },
        { "-PLSNSG", "light ice pellets, snow and snow grains" },
        { "-RA", "light rain" },
        { "-RADZ", "light rain and drizzle" },
        { "-RADZPL", "light rain, drizzle and ice pellets" },
        { "-RADZSG", "light rain, drizzle and snow grains" },
        { "-RADZSN", "light rain, drizzle and snow" },
        { "-RAPL", "light rain and ice pellets" },
        { "-RAPLDZ", "light rain, ice pellets and drizzle" },
        { "-RAPLSN", "light rain, ice pellets and snow" },
        { "-RASG", "light rain and snow grains" },
        { "-RASGDZ", "light rain, snow grains and drizzle" },
        { "-RASGSN", "light rain, snow grains and snow" },
        { "-RASN", "light rain and snow" },
        { "-RASNDZ", "light rain, snow and drizzle" },
        { "-RASNPL", "light rain, snow and ice pellets" },
        { "-RASNSG", "light rain, snow and snow grains" },
        { "-SG", "light snow grains" },
        { "-SGDZ", "light snow grains and drizzle" },
        { "-SGDZRA", "light snow grains, drizzle and rain" },
        { "-SGPL", "light snow grains and ice pellets" },
        { "-SGPLSN", "light snow grains, ice pellets and snow" },
        { "-SGRA", "light snow grains and rain" },
        { "-SGRADZ", "light snow grains, rain and drizzle" },
        { "-SGRASN", "light snow grains, rain and snow" },
        { "-SGSN", "light snow grains and snow" },
        { "-SGSNPL", "light snow grains, snow and ice pellets" },
        { "-SGSNRA", "light snow grains, snow and rain" },
        { "-SHGR", "light showers of hail" },
        { "-SHGRRA", "light showers of hail and rain" },
        { "-SHGRRASN", "light showers of hail, rain and snow" },
        { "-SHGRSN", "light showers of hail and snow" },
        { "-SHGRSNRA", "light showers of hail, snow and rain" },
        { "-SHGS", "light showers of snow pellets" },
        { "-SHGSRA", "light showers of snow pellets and rain" },
        { "-SHGSRASN", "light showers of snow pellets, rain and snow" },
        { "-SHGSSN", "light showers of snow pellets and snow" },
        { "-SHGSSNRA", "light showers of snow pellets, snow and rain" },
        { "-SHRA", "light showers of rain" },
        { "-SHRAGR", "light showers of rain and hail" },
        { "-SHRAGRSN", "light showers of rain, hail and snow" },
        { "-SHRAGS", "light showers of rain and snow pellets" },
        { "-SHRAGSSN", "light showers of rain, snow pellets and snow" },
        { "-SHRASN", "light showers of rain and snow" },
        { "-SHRASNGR", "light showers of rain, snow and hail" },
        { "-SHRASNGS", "light showers of rain, snow and snow pellets" },
        { "-SHSN", "light showers of snow" },
        { "-SHSNGR", "light showers of snow and hail" },
        { "-SHSNGRRA", "light showers of snow, hail and rain" },
        { "-SHSNGS", "light showers of snow and snow pellets" },
        { "-SHSNGSRA", "light showers of snow, snow pellets and rain" },
        { "-SHSNRA", "light showers of snow and rain" },
        { "-SHSNRAGR", "light showers of snow, rain and hail" },
        { "-SHSNRAGS", "light showers of snow, rain and snow pellets" },
        { "-SHUP", "light unidentified showers of precipitation" },
        { "-SN", "light snow" },
        { "-SNDZ", "light snow and drizzle" },
        { "-SNDZRA", "light snow, drizzle and rain" },
        { "-SNPL", "light snow and ice pellets" },
        { "-SNPLRA", "light snow, ice pellets and rain" },
        { "-SNPLSG", "light snow, ice pellets and snow grains" },
        { "-SNRA", "light snow and rain" },
        { "-SNRADZ", "light snow, rain and drizzle" },
        { "-SNRAPL", "light snow, rain and ice pellets" },
        { "-SNRASG", "light snow, rain and snow grains" },
        { "-SNSG", "light snow and snow grains" },
        { "-SNSGPL", "light snow, snow grains and ice pellets" },
        { "-SNSGRA", "light snow, snow grains and rain" },
        { "-SS", "light sandstorm" },
        { "-TSGR", "thunderstorm with light hail" },
        { "-TSGRRA", "thunderstorm with light hail and rain" },
        { "-TSGRRASN", "thunderstorm with light hail, rain and snow" },
        { "-TSGRSN", "thunderstorm with light hail and snow" },
        { "-TSGRSNRA", "thunderstorm with light hail, snow and rain" },
        { "-TSGS", "thunderstorm with light snow pellets" },
        { "-TSGSRA", "thunderstorm with light snow pellets and rain" },
        { "-TSGSRASN", "thunderstorm with light snow pellets, rain and snow" },
        { "-TSGSSN", "thunderstorm with light snow pellets and snow" },
        { "-TSGSSNRA", "thunderstorm with light snow pellets, snow and rain" },
        { "-TSRA", "thunderstorm with light rain" },
        { "-TSRAGR", "thunderstorm with light rain and hail" },
        { "-TSRAGRSN", "thunderstorm with light rain, hail and snow" },
        { "-TSRAGS", "thunderstorm with light rain and snow pellets" },
        { "-TSRAGSSN", "thunderstorm with light rain, snow pellets and snow" },
        { "-TSRASN", "thunderstorm with light rain and snow" },
        { "-TSRASNGR", "thunderstorm with light rain, snow and hail" },
        { "-TSRASNGS", "thunderstorm with light rain, snow and snow pellets" },
        { "-TSSN", "thunderstorm with light snow" },
        { "-TSSNGR", "thunderstorm with light snow and hail" },
        { "-TSSNGRRA", "thunderstorm with light snow, hail and rain" },
        { "-TSSNGS", "thunderstorm with light snow and snow pellets" },
        { "-TSSNGSRA", "thunderstorm with light snow, snow pellets and rain" },
        { "-TSSNRA", "thunderstorm with light snow and rain" },
        { "-TSSNRAGR", "thunderstorm with light snow, rain and hail" },
        { "-TSSNRAGS", "thunderstorm with light snow, rain and snow pellets" },
        { "-TSUP", "thunderstorm with light unidentified precipitation" },
        { "-UP", "light unidentified precipitation" },
        { "BC", "patches" },
        { "BCFG", "patches of fog" },
        { "BL", "blowing" },
        { "BLDU", "blowing dust" },
        { "BLSA", "blowing sand" },
        { "BLSN", "blowing snow" },
        { "BR", "mist" },
        { "DR", "low drifting" },
        { "DRDU", "low drifting dust" },
        { "DRSA", "low drifting sand" },
        { "DRSN", "low drifting snow" },
        { "DS", "dust storm" },
        { "DU", "widespread dust" },
        { "DZ", "drizzle" },
        { "DZPL", "drizzle and ice pellets" },
        { "DZPLRA", "drizzle, ice pellets and rain" },
        { "DZRA", "drizzle and rain" },
        { "DZRAPL", "drizzle, rain and ice pellets" },
        { "DZRASG", "drizzle, rain and snow grains" },
        { "DZRASN", "drizzle, rain and snow" },
        { "DZSG", "drizzle and snow grains" },
        { "DZSGRA", "drizzle, snow grains and rain" },
        { "DZSN", "drizzle and snow" },
        { "DZSNRA", "drizzle, snow and rain" },
        { "FC", "funnel cloud tornado waterspout" },
        { "FG", "fog" },
        { "FU", "smoke" },
        { "FZ", "freezing" },
        { "FZDZ", "freezing drizzle" },
        { "FZDZRA", "freezing drizzle and rain" },
        { "FZFG", "freezing fog" },
        { "FZRA", "freezing rain" },
        { "FZRADZ", "freezing rain and drizzle" },
        { "FZUP", "unidentified freezing precipitation" },
        { "FZRASN", "freezing rain and snow" },
        { "FZRAPL", "freezing rain and ice pellets" },
        { "FZRASG", "freezing rain and snow grains" },
        { "FZDZSG", "freezing drizzle and snow grains" },
        { "FZDZSN", "freezing drizzle and snow" },
        { "FZDZPL", "freezing drizzle and ice pellets" },
        { "GR", "hail" },
        { "GS", "small hail, snow pellets" },
        { "HZ", "haze" },
        { "IC", "ice crystals" },
        { "MI", "shallow" },
        { "MIFG", "shallow fog" },
        { "NSW", "no significant weather" },
        { "PL", "ice pellets" },
        { "PLDZ", "ice pellets and drizzle" },
        { "PLDZRA", "ice pellets, drizzle and rain" },
        { "PLRA", "ice pellets and rain" },
        { "PLRADZ", "ice pellets, rain and drizzle" },
        { "PLRASN", "ice pellets, rain and snow" },
        { "PLSG", "ice pellets and snow grains" },
        { "PLSGSN", "ice pellets, snow grains and snow" },
        { "PLSN", "ice pellets and snow" },
        { "PLSNRA", "ice pellets, snow and rain" },
        { "PLSNSG", "ice pellets, snow and snow grains" },
        { "PO", "well developed dust, sand whirls" },
        { "PR", "partial" },
        { "PRFG", "partial fog" },
        { "PY", "spray" },
        { "RA", "rain" },
        { "RADZ", "rain and drizzle" },
        { "RADZPL", "rain, drizzle and ice pellets" },
        { "RADZSG", "rain, drizzle and snow grains" },
        { "RADZSN", "rain, drizzle and snow" },
        { "RAPL", "rain and ice pellets" },
        { "RAPLDZ", "rain, ice pellets and drizzle" },
        { "RAPLSN", "rain, ice pellets and snow" },
        { "RASG", "rain and snow grains" },
        { "RASGDZ", "rain, snow grains and drizzle" },
        { "RASGSN", "rain, snow grains and snow" },
        { "RASN", "rain and snow" },
        { "RASNDZ", "rain, snow and drizzle" },
        { "RASNPL", "rain, snow and ice pellets" },
        { "RASNSG", "rain, snow and snow grains" },
        { "SA", "sand" },
        { "SG", "snow grains" },
        { "SGDZ", "snow grains and drizzle" },
        { "SGDZRA", "snow grains, drizzle and rain" },
        { "SGPL", "snow grains and ice pellets" },
        { "SGPLSN", "snow grains, ice pellets and snow" },
        { "SGRA", "snow grains and rain" },
        { "SGRADZ", "snow grains, rain and drizzle" },
        { "SGRASN", "snow grains, rain and snow" },
        { "SGSN", "snow grains and snow" },
        { "SGSNPL", "snow grains, snow and ice pellets" },
        { "SGSNRA", "snow grains, snow and rain" },
        { "SH", "showers" },
        { "SHGR", "showers of hail" },
        { "SHGRRA", "showers of hail and rain" },
        { "SHGRRASN", "showers of hail, rain and snow" },
        { "SHGRSN", "showers of hail and snow" },
        { "SHGRSNRA", "showers of hail, snow and rain" },
        { "SHGS", "showers of snow pellets" },
        { "SHGSRA", "showers of snow pellets and rain" },
        { "SHGSRASN", "showers of snow pellets, rain and snow" },
        { "SHGSSN", "showers of snow pellets and snow" },
        { "SHGSSNRA", "showers of snow pellets, snow and rain" },
        { "SHRA", "showers of rain" },
        { "SHRAGR", "showers of rain and hail" },
        { "SHRAGRSN", "showers of rain, hail and snow" },
        { "SHRAGS", "showers of rain and snow pellets" },
        { "SHRAGSSN", "showers of rain, snow pellets and snow" },
        { "SHRASN", "showers of rain and snow" },
        { "SHRASNGR", "showers of rain, snow and hail" },
        { "SHRASNGS", "showers of rain, snow and snow pellets" },
        { "SHSN", "showers of snow" },
        { "SHSNGR", "showers of snow and hail" },
        { "SHSNGRRA", "showers of snow, hail and rain" },
        { "SHSNGS", "showers of snow and snow pellets" },
        { "SHSNGSRA", "showers of snow, snow pellets and rain" },
        { "SHSNRA", "showers of snow and rain" },
        { "SHSNRAGR", "showers of snow, rain and hail" },
        { "SHSNRAGS", "showers of snow, rain and snow pellets" },
        { "SHUP", "unidentified showers of precipitation" },
        { "SN", "snow" },
        { "SNDZ", "snow and drizzle" },
        { "SNDZRA", "snow, drizzle and rain" },
        { "SNPL", "snow and ice pellets" },
        { "SNPLRA", "snow, ice pellets and rain" },
        { "SNPLSG", "snow, ice pellets and snow grains" },
        { "SNRA", "snow and rain" },
        { "SNRADZ", "snow, rain and drizzle" },
        { "SNRAPL", "snow, rain and ice pellets" },
        { "SNRASG", "snow, rain and snow grains" },
        { "SNSG", "snow and snow grains" },
        { "SNSGPL", "snow, snow grains and ice pellets" },
        { "SNSGRA", "snow, snow grains and rain" },
        { "SQ", "squalls" },
        { "SS", "sandstorm" },
        { "TS", "thunderstorm" },
        { "TSGR", "thunderstorm with hail" },
        { "TSGRRA", "thunderstorm with hail and rain" },
        { "TSGRRASN", "thunderstorm with hail, rain and snow" },
        { "TSGRSN", "thunderstorm with hail and snow" },
        { "TSGRSNRA", "thunderstorm with hail, snow and rain" },
        { "TSGS", "thunderstorm with snow pellets" },
        { "TSGSRA", "thunderstorm with snow pellets and rain" },
        { "TSGSRASN", "thunderstorm with snow pellets, rain and snow" },
        { "TSGSSN", "thunderstorm with snow pellets and snow" },
        { "TSGSSNRA", "thunderstorm with snow pellets, snow and rain" },
        { "TSRA", "thunderstorm with rain" },
        { "TSRAGR", "thunderstorm with rain and hail" },
        { "TSRAGRSN", "thunderstorm with rain, hail and snow" },
        { "TSRAGS", "thunderstorm with rain and snow pellets" },
        { "TSRAGSSN", "thunderstorm with rain, snow pellets and snow" },
        { "TSRASN", "thunderstorm with rain and snow" },
        { "TSRASNGR", "thunderstorm with rain, snow and hail" },
        { "TSRASNGS", "thunderstorm with rain, snow and snow pellets" },
        { "TSSN", "thunderstorm with snow" },
        { "TSSNGR", "thunderstorm with snow and hail" },
        { "TSSNGRRA", "thunderstorm with snow, hail and rain" },
        { "TSSNGS", "thunderstorm with snow and snow pellets" },
        { "TSSNGSRA", "thunderstorm with snow, snow pellets and rain" },
        { "TSSNRA", "thunderstorm with snow and rain" },
        { "TSSNRAGR", "thunderstorm with snow, rain and hail" },
        { "TSSNRAGS", "thunderstorm with snow, rain and snow pellets" },
        { "TSUP", "thunderstorm with unidentified precipitation" },
        { "UP", "unknown precipitation" },
        { "VA", "volcanic ash" },
        { "VCBLDU", "blowing dust in the vicinity" },
        { "VCBLSA", "blowing sand in the vicinity" },
        { "VCBLSN", "blowing snow in the vicinity" },
        { "VCDS", "duststorm in the vicinity" },
        { "VCFC", "funnel cloud in the vicinity" },
        { "VCFG", "fog in the vicinity" },
        { "VCPO", "dust/sand whirls in the vicinity" },
        { "VCSH", "showers in the vicinity" },
        { "VCSS", "sandstorm in the vicinity" },
        { "VCTS", "thunderstorm in the vicinity" },
        { "VCVA", "volcanic ash in the vicinity" },
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="PresentWeather"/> class.
    /// </summary>
    public PresentWeather()
    {
        EnsureDefaultWeatherTypes();

        Template = new Template { Text = "{weather}", Voice = "{weather}", };
    }

    /// <summary>
    /// Gets or sets the dictionary of present weather types.
    /// </summary>
    public Dictionary<string, WeatherDescriptorType> PresentWeatherTypes { get; set; } = new();

    /// <summary>
    /// Gets or sets the legacy weather types. This property is obsolete and should not be used.
    /// </summary>
    [Obsolete("Use 'PresentWeatherTypes' instead")]
    [JsonPropertyName("WeatherTypes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Dictionary<string, string>? LegacyWeatherTypes
    {
        get
        {
            return null;
        }

        set
        {
            if (value != null)
            {
                foreach (var kvp in value)
                {
                    PresentWeatherTypes[kvp.Key] = new WeatherDescriptorType(kvp.Key, kvp.Value);
                }
            }
        }
    }

    /// <summary>
    /// Gets or sets the legacy weather descriptors. This property is obsolete and should not be used.
    /// </summary>
    [Obsolete("Use 'PresentWeatherTypes' instead")]
    [JsonPropertyName("weatherDescriptors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Dictionary<string, string>? LegacyWeatherDescriptors
    {
        get
        {
            return null;
        }

        set
        {
            if (value != null)
            {
                foreach (var kvp in value)
                {
                    PresentWeatherTypes[kvp.Key] = new WeatherDescriptorType(kvp.Key, kvp.Value);
                }
            }
        }
    }

    /// <summary>
    /// Adds the default weather types that a profile leaves out.
    /// </summary>
    void IJsonOnDeserialized.OnDeserialized()
    {
        EnsureDefaultWeatherTypes();
    }

    /// <summary>
    /// Creates a new instance of <see cref="PresentWeather"/> that is a copy of the current instance.
    /// </summary>
    /// <returns>A new <see cref="PresentWeather"/> instance that is a copy of this instance.</returns>
    public PresentWeather Clone()
    {
        return (PresentWeather)MemberwiseClone();
    }

    /// <summary>
    /// Ensures that the default weather types are present in the dictionary.
    /// </summary>
    public void EnsureDefaultWeatherTypes()
    {
        foreach (var kvp in s_defaultWeatherDescriptors)
        {
            if (!PresentWeatherTypes.ContainsKey(kvp.Key))
            {
                PresentWeatherTypes[kvp.Key] = new WeatherDescriptorType(kvp.Key, kvp.Value);
            }
        }

        // Sort the dictionary by keys after insertion
        PresentWeatherTypes = PresentWeatherTypes
            .OrderBy(kvp => kvp.Key) // Sort by the key alphabetically
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }

    /// <summary>
    /// Represents a weather descriptor type with text and spoken components.
    /// </summary>
    public record WeatherDescriptorType
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="WeatherDescriptorType"/> class.
        /// </summary>
        /// <param name="text">The text component of the weather descriptor.</param>
        /// <param name="spoken">The spoken component of the weather descriptor.</param>
        public WeatherDescriptorType(string text, string spoken)
        {
            Text = text;
            Spoken = spoken;
        }

        /// <summary>
        /// Gets or sets the text component of the weather descriptor.
        /// </summary>
        public string Text { get; set; }

        /// <summary>
        /// Gets or sets the spoken component of the weather descriptor.
        /// </summary>
        public string Spoken { get; set; }
    }
}
