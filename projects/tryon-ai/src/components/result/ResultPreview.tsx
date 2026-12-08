import React from 'react';
import { InfoIcon, PlayIcon } from 'lucide-react';
import { useAppContext } from '../../contexts/AppContext';
import { useLanguage } from '../../contexts/LanguageContext';

const ResultPreview: React.FC = () => {
  const { 
    modelImage, 
    garmentImage, 
    resultImage, 
    isGenerating,
    generationStatus,
    startGeneration,
    isModelReady,
    category
  } = useAppContext();
  const { t } = useLanguage();

  const canGenerate = modelImage && garmentImage && isModelReady && category && !isGenerating;

  const getStatusMessage = () => {
    switch (generationStatus) {
      case 'pending':
        return t('studio.waitingToStart');
      case 'processing':
        return t('studio.processingRequest');
      case 'completed':
        return resultImage ? t('studio.generationCompleted') : t('studio.waitingToStart');
      case 'failed':
        return t('studio.generationFailed');
      default:
        return t('studio.uploadImages');
    }
  };

  return (
    <div className="bg-[#222222] rounded-lg border border-[#333333] p-6 h-full flex flex-col">
      <div className="flex items-center justify-between mb-4">
        <div className="flex items-center">
          <h2 className="text-lg font-medium">{t('studio.result')}</h2>
          <button className="ml-1 text-gray-400 hover:text-gray-300 transition-colors duration-150">
            <InfoIcon size={16} />
          </button>
        </div>
        <div className="h-8 w-8 flex items-center justify-center rounded-full border border-gray-500 text-gray-400">
          3
        </div>
      </div>
      
      <div className="flex-1 flex flex-col">
        <div className="flex-1 relative mb-4">
          <div className="absolute inset-0 bg-[#1A1A1A] border border-[#333333] rounded-lg flex items-center justify-center overflow-hidden">
            {resultImage ? (
              <img 
                src={resultImage} 
                alt="Generated result" 
                className="max-w-full max-h-full object-contain"
                onError={(e) => {
                  console.error('Failed to load result image:', e);
                  e.currentTarget.src = garmentImage || '';
                }}
              />
            ) : (
              <div className="text-center p-4">
                <div className="text-gray-400 text-sm mb-2">{getStatusMessage()}</div>
                {generationStatus === 'processing' && (
                  <div className="w-24 h-24 mx-auto">
                    <div className="animate-spin rounded-full h-24 w-24 border-b-2 border-[#F8D74B]"></div>
                  </div>
                )}
              </div>
            )}
          </div>
        </div>
        
        <button
          onClick={startGeneration}
          disabled={!canGenerate}
          className={`w-full py-3 rounded-md font-medium flex items-center justify-center transition-all duration-150 ${
            !canGenerate
              ? 'bg-gray-600 text-gray-400 cursor-not-allowed'
              : 'bg-[#F8D74B] hover:bg-[#f9df6e] text-black'
          }`}
        >
          {isGenerating ? (
            <>
              <svg className="animate-spin -ml-1 mr-2 h-4 w-4 text-black\" xmlns="http://www.w3.org/2000/svg\" fill="none\" viewBox="0 0 24 24">
                <circle className="opacity-25\" cx="12\" cy="12\" r="10\" stroke="currentColor\" strokeWidth="4"></circle>
                <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4zm2 5.291A7.962 7.962 0 014 12H0c0 3.042 1.135 5.824 3 7.938l3-2.647z"></path>
              </svg>
              {generationStatus === 'pending' ? t('studio.starting') : t('studio.processing')}
            </>
          ) : (
            <>
              <PlayIcon size={18} className="mr-2" />
              {t('studio.generate')}
            </>
          )}
        </button>
      </div>
    </div>
  );
};

export default ResultPreview;