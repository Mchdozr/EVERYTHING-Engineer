import React, { useEffect, useState } from 'react';
import { supabase } from '../../lib/supabase';
import type { Database } from '../../lib/database.types';
import { Download, Calendar, Clock, Heart, Trash2 } from 'lucide-react';
import { useLanguage } from '../../contexts/LanguageContext';

type Generation = Database['public']['Tables']['generations']['Row'];

type Filter = 'all' | 'favorites';

const GalleryView: React.FC = () => {
  const [generations, setGenerations] = useState<Generation[]>([]);
  const [loading, setLoading] = useState(true);
  const [filter, setFilter] = useState<Filter>('all');
  const { t, formatDate, formatTime } = useLanguage();

  useEffect(() => {
    fetchGenerations();
  }, [filter]);

  useEffect(() => {
    const channel = supabase.channel('gallery_realtime')
      .on('postgres_changes', {
        event: '*',
        schema: 'public',
        table: 'generations',
        filter: `deleted_at.is.null${filter === 'favorites' ? ' AND is_favorite.eq.true' : ''}`
      }, (payload) => {
        if (payload.eventType === 'UPDATE') {
          const updatedGeneration = payload.new as Generation;
          if (updatedGeneration.deleted_at) {
            setGenerations(prev => prev.filter(g => g.id !== updatedGeneration.id));
          } else if (filter === 'favorites') {
            if (updatedGeneration.is_favorite) {
              setGenerations(prev => {
                if (!prev.find(g => g.id === updatedGeneration.id)) {
                  return [updatedGeneration, ...prev];
                }
                return prev.map(g => g.id === updatedGeneration.id ? updatedGeneration : g);
              });
            } else {
              setGenerations(prev => prev.filter(g => g.id !== updatedGeneration.id));
            }
          } else {
            setGenerations(prev => prev.map(g => g.id === updatedGeneration.id ? updatedGeneration : g));
          }
        }
      })
      .subscribe();

    return () => {
      supabase.removeChannel(channel);
    };
  }, [filter]);

  const fetchGenerations = async () => {
    try {
      setLoading(true);
      let query = supabase
        .from('generations')
        .select('*')
        .eq('status', 'completed')
        .is('deleted_at', null)
        .not('result_image_url', 'is', null);

      if (filter === 'favorites') {
        query = query.eq('is_favorite', true);
      }

      const { data, error } = await query.order('created_at', { ascending: false });

      if (error) throw error;
      
      setGenerations(data || []);
    } catch (error) {
      console.error('Error fetching generations:', error);
    } finally {
      setLoading(false);
    }
  };

  const handleDownload = async (url: string) => {
    try {
      const response = await fetch(url);
      const blob = await response.blob();
      const downloadUrl = window.URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = downloadUrl;
      link.download = `generation-${new Date().getTime()}.png`;
      document.body.appendChild(link);
      link.click();
      document.body.removeChild(link);
      window.URL.revokeObjectURL(downloadUrl);
    } catch (error) {
      console.error('Error downloading image:', error);
    }
  };

  const toggleFavorite = async (generation: Generation) => {
    try {
      const { data, error } = await supabase.rpc('toggle_favorite', {
        generation_id: generation.id
      });

      if (error) {
        console.error('Toggle favorite error:', error);
        throw error;
      }

      if (data) {
        setGenerations(prev =>
          prev.map(g => g.id === generation.id ? { ...g, is_favorite: data.is_favorite } : g)
        );
      }
    } catch (error) {
      console.error('Error toggling favorite:', error);
    }
  };

  const handleDelete = async (generation: Generation) => {
    try {
      const { error } = await supabase.rpc('soft_delete_generation', {
        generation_id: generation.id
      });

      if (error) {
        throw error;
      }

      setGenerations(prev => prev.filter(g => g.id !== generation.id));
    } catch (error) {
      console.error('Error deleting generation:', error);
    }
  };

  if (loading) {
    return (
      <div className="flex items-center justify-center h-full">
        <div className="animate-spin rounded-full h-8 w-8 border-b-2 border-[#F8D74B]"></div>
      </div>
    );
  }

  return (
    <div className="p-6 h-full flex flex-col">
      <div className="flex items-center justify-between mb-6 flex-shrink-0">
        <h2 className="text-2xl font-bold">{t('gallery.title')}</h2>
        <div className="flex gap-2">
          <button
            onClick={() => setFilter('all')}
            className={`px-4 py-2 rounded-lg transition-colors duration-150 ${
              filter === 'all'
                ? 'bg-[#F8D74B] text-black'
                : 'bg-[#333333] text-gray-300 hover:bg-[#444444]'
            }`}
          >
            {t('gallery.all')}
          </button>
          <button
            onClick={() => setFilter('favorites')}
            className={`px-4 py-2 rounded-lg transition-colors duration-150 ${
              filter === 'favorites'
                ? 'bg-[#F8D74B] text-black'
                : 'bg-[#333333] text-gray-300 hover:bg-[#444444]'
            }`}
          >
            {t('gallery.favorites')}
          </button>
        </div>
      </div>
      
      {generations.length === 0 ? (
        <div className="text-center text-gray-400 py-12">
          <p>{filter === 'favorites' ? t('gallery.noFavorites') : t('gallery.noGenerations')}</p>
        </div>
      ) : (
        <div className="flex-1 overflow-y-auto">
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-6 pb-6">
            {generations.map((generation) => (
              <div
                key={generation.id}
                className="bg-[#222222] rounded-lg overflow-hidden border border-[#333333] group"
              >
                <div className="aspect-[3/4] relative overflow-hidden">
                  <img
                    src={generation.result_image_url!}
                    alt="Generated result"
                    className="w-full h-full object-cover"
                  />
                  <div className="absolute inset-0 bg-black bg-opacity-50 opacity-0 group-hover:opacity-100 transition-opacity duration-200 flex items-center justify-center gap-3">
                    <button
                      onClick={() => handleDownload(generation.result_image_url!)}
                      className="bg-[#F8D74B] text-black p-3 rounded-full hover:bg-[#f9df6e] transition-colors duration-150 flex-shrink-0"
                      title={t('gallery.download')}
                    >
                      <Download size={20} />
                    </button>
                    <button
                      onClick={() => toggleFavorite(generation)}
                      className={`p-3 rounded-full transition-colors duration-150 flex-shrink-0 ${
                        generation.is_favorite
                          ? 'bg-red-500 text-white hover:bg-red-600'
                          : 'bg-white text-gray-800 hover:bg-gray-100'
                      }`}
                      title={generation.is_favorite ? t('gallery.removeFromFavorites') : t('gallery.addToFavorites')}
                    >
                      <Heart size={20} fill={generation.is_favorite ? 'white' : 'none'} />
                    </button>
                    <button
                      onClick={() => handleDelete(generation)}
                      className="bg-white text-gray-800 p-3 rounded-full hover:bg-gray-100 transition-colors duration-150 flex-shrink-0"
                      title={t('gallery.moveToTrash')}
                    >
                      <Trash2 size={20} />
                    </button>
                  </div>
                </div>
                <div className="p-4">
                  <div className="flex items-center justify-between mb-2">
                    <div className="flex items-center text-sm text-gray-400">
                      <Calendar size={16} className="mr-1" />
                      {formatDate(generation.created_at)}
                    </div>
                    <div className="flex items-center text-sm text-gray-400">
                      <Clock size={16} className="mr-1" />
                      {formatTime(generation.created_at)}
                    </div>
                  </div>
                  <div className="flex items-center justify-between">
                    <span className="text-sm font-medium capitalize px-2 py-1 bg-[#333333] rounded">
                      {t(`studio.${generation.category.replace('-', '')}`)}
                    </span>
                    <span className="text-sm text-gray-400 capitalize">
                      {t(`settings.${generation.performance_mode}`)}
                    </span>
                  </div>
                </div>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};

export default GalleryView;